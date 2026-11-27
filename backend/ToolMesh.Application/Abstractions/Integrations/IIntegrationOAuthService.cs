using ToolMesh.Application;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application.Interfaces;

public interface IIntegrationOAuthService
{
    IReadOnlyList<IntegrationProviderCatalogDto> GetCatalog();
    Task<string> CreateAuthorizationUrlAsync(
        Guid userId,
        Guid workspaceId,
        IntegrationProvider provider,
        CancellationToken cancellationToken);
    Task CompleteAuthorizationAsync(
        IntegrationProvider provider,
        string code,
        string state,
        CancellationToken cancellationToken);
}
