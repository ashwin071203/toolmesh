using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Services;

public sealed class McpServerLifecycleHostedService(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<McpServerLifecycleHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consecutiveFailures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var gateway = scope.ServiceProvider.GetRequiredService<IMcpGatewayService>();
                await gateway.CheckEnabledServersAsync(stoppingToken);
                consecutiveFailures = 0;
                logger.LogDebug("MCP server health and discovery cycle completed.");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (IsTransientDependencyFailure(exception))
            {
                consecutiveFailures++;
                var retryDelay = TimeSpan.FromSeconds(
                    Math.Min(30, Math.Pow(2, Math.Min(consecutiveFailures, 5))));
                logger.LogWarning(
                    exception,
                    "MCP lifecycle check failed because a dependency is unavailable. Retrying in {RetryDelaySeconds} seconds.",
                    retryDelay.TotalSeconds);
                try
                {
                    await Task.Delay(retryDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }

    private static bool IsTransientDependencyFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is NpgsqlException or
                RedisException or
                HttpRequestException or
                IOException or
                TimeoutException)
            {
                return true;
            }

            if (current is OperationCanceledException)
            {
                return false;
            }
        }

        return false;
    }
}
