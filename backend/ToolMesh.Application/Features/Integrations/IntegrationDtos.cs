using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed record IntegrationAuthorizationUrlResponse(string AuthorizationUrl);

public sealed record IntegrationProviderCatalogDto(
    string Provider,
    string DisplayName,
    bool IsConfigured,
    string RequestedScopes);

public sealed record IntegrationConnectionDto(
    Guid Id,
    Guid WorkspaceId,
    Guid UserId,
    string Provider,
    string DisplayName,
    string ExternalAccountId,
    string Status,
    string? HealthMessage,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? LastHealthCheckedAt,
    string? Scopes,
    DateTime? AccessTokenExpiresAtUtc,
    DateTime? RefreshTokenExpiresAtUtc);
