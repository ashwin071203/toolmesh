using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace ToolMesh.API.Health;

public sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var latency = await redis.GetDatabase().PingAsync().WaitAsync(cancellationToken);
        return HealthCheckResult.Healthy($"Redis is reachable ({latency.TotalMilliseconds:F0} ms).");
    }
}
