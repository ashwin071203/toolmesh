using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ToolMesh.Tests;

public sealed class HealthEndpointsTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public HealthEndpointsTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.WithWebHostBuilder(builder =>
            builder.UseContentRoot(AppContext.BaseDirectory)).CreateClient();
    }

    [Fact]
    public async Task Live_reports_healthy_without_checking_external_dependencies()
    {
        var response = await _client.GetAsync("/api/v1/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.NotNull(body);
        Assert.Equal("Healthy", body.Status);
        Assert.Contains("self", body.Checks.Keys);
        Assert.DoesNotContain("postgresql", body.Checks.Keys);
        Assert.DoesNotContain("redis", body.Checks.Keys);
    }

    private sealed record HealthResponse(
        string Status,
        Dictionary<string, HealthCheckStatus> Checks);

    private sealed record HealthCheckStatus(string Status, string? Description);
}
