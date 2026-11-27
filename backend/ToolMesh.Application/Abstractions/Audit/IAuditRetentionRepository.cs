namespace ToolMesh.Application.Interfaces;

public interface IAuditRetentionRepository
{
    Task<long> PruneExpiredAsync(
        int retentionDays,
        CancellationToken cancellationToken);
}
