using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ToolMesh.Application;
using ToolMesh.Infrastructure;

namespace ToolMesh.Tests;

/// <summary>
/// Regressions found while running the stack against live local services:
/// host wiring that unit tests with hand-built fakes did not exercise.
/// </summary>
public sealed class LocalRuntimeWiringTests
{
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
