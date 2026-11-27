using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application.Interfaces;

public interface IIntegrationRepository
{
    Task<IntegrationConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IntegrationConnection?> GetForWorkspaceAsync(Guid workspaceId, IntegrationProvider provider, CancellationToken cancellationToken);
    Task<IReadOnlyList<IntegrationConnection>> ListForWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken);
    Task AddAsync(IntegrationConnection connection, CancellationToken cancellationToken);
    Task UpdateAsync(IntegrationConnection connection, CancellationToken cancellationToken);
    Task RemoveAsync(IntegrationConnection connection, CancellationToken cancellationToken);
}
