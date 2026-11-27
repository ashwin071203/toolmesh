using Microsoft.Extensions.Diagnostics.HealthChecks;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.API.Health;

public sealed class DatabaseHealthCheck(ToolMeshDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
        return canConnect
            ? HealthCheckResult.Healthy("PostgreSQL is reachable.")
            : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
    }
}
