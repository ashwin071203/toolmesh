using ToolMesh.Domain.Enums;

namespace ToolMesh.Application.Interfaces;

public interface IIntegrationTokenRefresher
{
    IReadOnlyCollection<IntegrationProvider> Providers { get; }
    Task<IntegrationOAuthToken> RefreshAsync(
        IntegrationProvider provider,
        string refreshToken,
        CancellationToken cancellationToken);
}

public sealed record IntegrationOAuthToken(
    string AccessToken,
    string? RefreshToken,
    string? Scopes,
    DateTime? AccessTokenExpiresAtUtc,
    DateTime? RefreshTokenExpiresAtUtc,
    string? ExternalAccountId = null,
    string? AccountName = null);
