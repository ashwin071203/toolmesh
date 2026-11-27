using ToolMesh.Domain.Enums;

namespace ToolMesh.Application.Interfaces;

public interface IIntegrationOAuthProvider
{
    IReadOnlyCollection<IntegrationProvider> Providers { get; }
    bool IsConfigured(IntegrationProvider provider);
    bool SupportsPkce(IntegrationProvider provider);
    string CreateAuthorizationUrl(IntegrationProvider provider, string state, string? codeChallenge);
    Task<IntegrationOAuthToken> ExchangeCodeAsync(
        IntegrationProvider provider,
        string code,
        string? codeVerifier,
        CancellationToken cancellationToken);
    bool SupportsRevocation(IntegrationProvider provider);
    Task RevokeAsync(
        IntegrationProvider provider,
        string accessToken,
        string? refreshToken,
        CancellationToken cancellationToken);
}
