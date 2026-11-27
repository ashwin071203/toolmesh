using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ToolMesh.API.Controllers;

[ApiController]
[Route("api/v1/health")]
public sealed class HealthController(HealthCheckService healthChecks) : ControllerBase
{
    [HttpGet("live")]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    public Task<IActionResult> Live(CancellationToken cancellationToken) =>
        CheckAsync("live", cancellationToken);

    [HttpGet("ready")]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Ready(CancellationToken cancellationToken) =>
        CheckAsync("ready", cancellationToken);

    private async Task<IActionResult> CheckAsync(string tag, CancellationToken cancellationToken)
    {
        var report = await healthChecks.CheckHealthAsync(
            registration => registration.Tags.Contains(tag),
            cancellationToken);
        var response = new HealthResponse(
            report.Status.ToString(),
            report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new HealthCheckStatus(entry.Value.Status.ToString(), entry.Value.Description)));

        return report.Status == HealthStatus.Healthy
            ? Ok(response)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }
}

public sealed record HealthResponse(
    string Status,
    IReadOnlyDictionary<string, HealthCheckStatus> Checks);

public sealed record HealthCheckStatus(string Status, string? Description);
