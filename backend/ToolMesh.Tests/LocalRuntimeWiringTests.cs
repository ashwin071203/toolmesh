using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ToolMesh.Application;
using ToolMesh.Infrastructure;

namespace ToolMesh.Tests;

/// <summary>
/// Regressions found while running the stack against live local services:
/// host wiring that unit tests with hand-built fakes did not exercise.
/// </summary>
public sealed class LocalRuntimeWiringTests
{
    [Fact]
    public void Render_postgres_url_is_normalized_for_npgsql()
    {
        var connectionString = DependencyInjection.NormalizePostgresConnectionString(
            "postgresql://tool%40mesh:pass%3Aword@db.example:5432/toolmesh?sslmode=require");
        var options = new NpgsqlConnectionStringBuilder(connectionString);

        Assert.Equal("db.example", options.Host);
        Assert.Equal(5432, options.Port);
        Assert.Equal("toolmesh", options.Database);
        Assert.Equal("tool@mesh", options.Username);
        Assert.Equal("pass:word", options.Password);
        Assert.Equal(SslMode.Require, options.SslMode);
    }

    [Fact]
    public void Render_redis_url_is_parsed_for_stackexchange_redis()
    {
        var options = DependencyInjection.ParseRedisConnectionString(
            "rediss://default:cache%3Asecret@cache.example:6380");

        Assert.Contains(options.EndPoints, endpoint =>
            endpoint is System.Net.DnsEndPoint dnsEndpoint &&
            dnsEndpoint.Host == "cache.example" &&
            dnsEndpoint.Port == 6380);
        Assert.Equal("default", options.User);
        Assert.Equal("cache:secret", options.Password);
        Assert.True(options.Ssl);
    }

    [Theory]
    [InlineData("http://localhost:9000", "localhost:9000", false)]
    [InlineData("https://storage.example.com", "storage.example.com", true)]
    [InlineData("https://storage.example.com:9443/", "storage.example.com:9443", true)]
    [InlineData("minio:9000", "minio:9000", false)]
    public void Minio_endpoint_accepts_urls_and_host_port(string endpoint, string expectedHost, bool expectedSsl)
    {
        var (host, useSsl) = DependencyInjection.ParseMinioEndpoint(endpoint);

        Assert.Equal(expectedHost, host);
        Assert.Equal(expectedSsl, useSsl);
    }

    [Theory]
    [InlineData("ftp://localhost:9000")]
    [InlineData("http://localhost:9000/bucket")]
    public void Minio_endpoint_rejects_unsupported_urls(string endpoint)
    {
        Assert.Throws<InvalidOperationException>(() => DependencyInjection.ParseMinioEndpoint(endpoint));
    }

    [Fact]
    public void Worker_host_can_construct_the_mcp_gateway_service()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = "Host=localhost;Database=toolmesh;Username=u;Password=p",
            ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
        });
        builder.Services.AddInfrastructure(builder.Configuration);

        using var provider = builder.Services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<McpGatewayService>());
    }
}
