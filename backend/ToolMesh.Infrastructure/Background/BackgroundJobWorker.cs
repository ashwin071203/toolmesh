using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StackExchange.Redis;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;

namespace ToolMesh.Infrastructure.Background;

public sealed class BackgroundJobWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<BackgroundJobWorker> logger,
    IConfiguration configuration) : BackgroundService
{
    private const int AuditRetentionBatchSize = 5_000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextExecutionRecoveryAtUtc = DateTime.MinValue;
        var nextAuditRetentionAtUtc = DateTime.MinValue;
        var consecutiveFailures = 0;
        var auditRetentionDays = configuration.GetValue<int>("Audit:RetentionDays");
        if (auditRetentionDays < 0 ||
            auditRetentionDays is > 0 and (< 30 or > 3_650))
        {
            throw new InvalidOperationException(
                "Audit:RetentionDays must be 0 (disabled) or between 30 and 3650.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var ingestionService = scope.ServiceProvider.GetRequiredService<IKnowledgeIngestionService>();
                var sourceService = scope.ServiceProvider.GetRequiredService<IKnowledgeSourceService>();
                if (auditRetentionDays > 0 && DateTime.UtcNow >= nextAuditRetentionAtUtc)
                {
                    var pruned = await scope.ServiceProvider
                        .GetRequiredService<IAuditRetentionRepository>()
                        .PruneExpiredAsync(auditRetentionDays, stoppingToken);
                    ToolMeshTelemetry.RecordAuditEventsPruned(pruned);
                    if (pruned > 0)
                    {
                        logger.LogInformation(
                            "Audit retention removed {PrunedCount} expired events using a {RetentionDays}-day policy.",
                            pruned,
                            auditRetentionDays);
                    }

                    nextAuditRetentionAtUtc = pruned == AuditRetentionBatchSize
                        ? DateTime.UtcNow.AddMinutes(5)
                        : DateTime.UtcNow.AddDays(1);
                }

                if (DateTime.UtcNow >= nextExecutionRecoveryAtUtc)
                {
                    var recoveryService = scope.ServiceProvider
                        .GetRequiredService<IAgentExecutionRecoveryService>();
                    var recoveredCount = await recoveryService.RecoverInterruptedExecutionsAsync(
                        stoppingToken);
                    if (recoveredCount > 0)
                    {
                        logger.LogWarning(
                            "Marked {RecoveredCount} stale agent executions as recoverable after worker interruption.",
                            recoveredCount);
                    }

                    nextExecutionRecoveryAtUtc = DateTime.UtcNow.AddMinutes(1);
                }

                var processedIngestion = await ingestionService.ProcessNextAsync(stoppingToken);
                var processedSource = await sourceService.ProcessNextAsync(stoppingToken);
                var queueDepths = await scope.ServiceProvider
                    .GetRequiredService<IKnowledgeRepository>()
                    .GetQueueDepthsAsync(DateTime.UtcNow, stoppingToken);
                ToolMeshTelemetry.RecordWorkerQueueDepth(
                    queueDepths.Ingestion,
                    queueDepths.Sources);
                ToolMeshTelemetry.RecordWorkerPoll();
                consecutiveFailures = 0;
                if (!processedIngestion && !processedSource)
                {
                    logger.LogDebug("No pending knowledge ingestion or source synchronization jobs.");
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
            catch (Exception exception) when (
                !stoppingToken.IsCancellationRequested &&
                IsTransientDependencyFailure(exception))
            {
                consecutiveFailures++;
                var retryDelay = TimeSpan.FromSeconds(
                    Math.Min(30, Math.Pow(2, Math.Min(consecutiveFailures - 1, 5))));
                ToolMeshTelemetry.RecordWorkerFailure(GetFailureKind(exception));
                logger.LogError(
                    exception,
                    "Transient worker polling failure. Retrying in {RetryDelaySeconds} seconds.",
                    retryDelay.TotalSeconds);
                await Task.Delay(retryDelay, stoppingToken);
            }
        }
    }

    private static bool IsTransientDependencyFailure(Exception exception) =>
        exception is NpgsqlException or
            DbUpdateException or
            RedisException or
            HttpRequestException or
            IOException or
            OperationCanceledException or
            TimeoutException;

    private static string GetFailureKind(Exception exception) => exception switch
    {
        NpgsqlException or DbUpdateException => "database",
        RedisException => "redis",
        HttpRequestException => "http",
        IOException => "io",
        OperationCanceledException => "timeout",
        TimeoutException => "timeout",
        _ => "other",
    };
}
