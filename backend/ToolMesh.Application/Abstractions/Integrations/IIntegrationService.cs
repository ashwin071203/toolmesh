using ToolMesh.Application;

namespace ToolMesh.Application.Interfaces;

public interface IIntegrationService
{
    Task<IReadOnlyList<IntegrationConnectionDto>> ListAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken);
    Task<IntegrationConnectionDto> RefreshHealthAsync(Guid userId, Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);
    Task<string> GetAccessTokenForSourceSyncAsync(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);
    Task RemoveAsync(Guid userId, Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);
}
