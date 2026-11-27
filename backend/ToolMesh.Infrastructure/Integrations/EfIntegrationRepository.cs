using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure;

public sealed class EfIntegrationRepository : IIntegrationRepository
{
    private readonly ToolMeshDbContext _dbContext;

    public EfIntegrationRepository(ToolMeshDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IntegrationConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.IntegrationConnections
            .Include(connection => connection.Workspace)
            .Include(connection => connection.User)
            .FirstOrDefaultAsync(connection => connection.Id == id, cancellationToken);
    }

    public async Task<IntegrationConnection?> GetForWorkspaceAsync(Guid workspaceId, IntegrationProvider provider, CancellationToken cancellationToken)
    {
        return await _dbContext.IntegrationConnections
            .FirstOrDefaultAsync(connection =>
                connection.WorkspaceId == workspaceId &&
                connection.Provider == provider,
                cancellationToken);
    }

    public async Task<IReadOnlyList<IntegrationConnection>> ListForWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await _dbContext.IntegrationConnections
            .Where(connection => connection.WorkspaceId == workspaceId)
            .OrderByDescending(connection => connection.UpdatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        _dbContext.IntegrationConnections.Add(connection);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        _dbContext.IntegrationConnections.Update(connection);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        var sources = await _dbContext.KnowledgeSources
            .Where(source => source.IntegrationConnectionId == connection.Id)
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        foreach (var source in sources)
        {
            source.IsActive = false;
            source.Status = KnowledgeSourceStatus.NeedsReauthorization;
            source.IntegrationConnectionId = null;
            source.NextSyncAtUtc = null;
            source.SyncLeaseExpiresAtUtc = null;
            source.SyncLeaseId = null;
            source.LastError = "The integration was disconnected. Reconnect and register the source again.";
            source.UpdatedAt = now;
        }

        _dbContext.IntegrationConnections.Remove(connection);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
