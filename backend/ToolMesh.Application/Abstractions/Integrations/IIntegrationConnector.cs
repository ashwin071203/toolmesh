using ToolMesh.Domain.Enums;

namespace ToolMesh.Application.Interfaces;

public interface IIntegrationConnector
{
    IntegrationProvider Provider { get; }
    Task<IntegrationProviderCheck> CheckAsync(string accessToken, CancellationToken cancellationToken);
}

public sealed record IntegrationProviderCheck(
    bool IsConnected,
    string? ExternalAccountId,
    string? AccountName,
    string? Scopes,
    string Message);
