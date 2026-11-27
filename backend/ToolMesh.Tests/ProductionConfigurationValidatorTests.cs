using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ToolMesh.API.Configuration;
using ToolMesh.Infrastructure.Telemetry;

namespace ToolMesh.Tests;

public sealed class ProductionConfigurationValidatorTests
{
    [Fact]
    public void Validate_rejects_the_development_signing_key_in_production()
    {
        var configuration = CreateConfiguration(
            ("Jwt:Key", "development-toolmesh-key-change-me"),
            ("IntegrationCredentials:EncryptionKey", Convert.ToBase64String(new byte[32])));

        var exception = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(isProduction: true, configuration));

        Assert.Contains("Jwt:Key", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_rejects_missing_integration_encryption_key_in_production()
    {
        var configuration = CreateConfiguration(
            ("Jwt:Key", "a-production-signing-key-with-at-least-32-bytes"));

        var exception = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(isProduction: true, configuration));

        Assert.Contains("IntegrationCredentials:EncryptionKey", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_accepts_distinct_production_secrets_with_required_lengths()
    {
        var configuration = CreateConfiguration(
            ("Jwt:Key", "a-production-signing-key-with-at-least-32-bytes"),
            ("IntegrationCredentials:EncryptionKey", Convert.ToBase64String(Enumerable.Range(0, 32)
                .Select(value => (byte)value)
                .ToArray())));

        ProductionConfigurationValidator.Validate(isProduction: true, configuration);
    }

    [Fact]
    public void Validate_rejects_reuse_of_the_signing_key_for_credential_encryption()
    {
        var sharedKey = Enumerable.Range(0, 32)
            .Select(value => (byte)value)
            .ToArray();
        var configuration = CreateConfiguration(
            ("Jwt:Key", Encoding.UTF8.GetString(sharedKey)),
            ("IntegrationCredentials:EncryptionKey", Convert.ToBase64String(sharedKey)));

        var exception = Assert.Throws<InvalidOperationException>(() =>
            ProductionConfigurationValidator.Validate(isProduction: true, configuration));

        Assert.Contains("distinct", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_keeps_development_configuration_compatible()
    {
        var configuration = CreateConfiguration();

        ProductionConfigurationValidator.Validate(isProduction: false, configuration);
    }

    [Fact]
    public void QueryStringRedactingActivityProcessor_removes_sensitive_url_tags()
    {
        using var activity = new Activity("http-client");
        activity.SetTag("url.full", "https://provider.example/callback?code=secret");
        activity.SetTag("url.query", "?code=secret");
        activity.SetTag("http.url", "https://provider.example/callback?code=secret");
        activity.SetTag("http.target", "/callback?code=secret");
        activity.SetTag("http.request.method", "GET");

        new QueryStringRedactingActivityProcessor().OnEnd(activity);

        Assert.Null(activity.GetTagItem("url.full"));
        Assert.Null(activity.GetTagItem("url.query"));
        Assert.Null(activity.GetTagItem("http.url"));
        Assert.Null(activity.GetTagItem("http.target"));
        Assert.Equal("GET", activity.GetTagItem("http.request.method"));
    }

    [Fact]
    public void AddToolMeshTelemetry_rejects_non_http_otlp_endpoints()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Telemetry:Otlp:Endpoint"] = "file:///tmp/telemetry",
            })
            .Build();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddToolMeshTelemetry(configuration, "toolmesh-test"));

        Assert.Contains("HTTP or HTTPS", exception.Message, StringComparison.Ordinal);
    }

    private static IConfiguration CreateConfiguration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(value => value.Key, value => (string?)value.Value))
            .Build();
}
