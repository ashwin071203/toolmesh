using ToolMesh.Domain.Enums;

namespace ToolMesh.Domain;

public class IntegrationConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public IntegrationProvider Provider { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string ExternalAccountId { get; set; } = string.Empty;
    public string? AccessTokenEncrypted { get; set; }
    public string? RefreshTokenEncrypted { get; set; }
    public DateTime? AccessTokenExpiresAtUtc { get; set; }
    public DateTime? RefreshTokenExpiresAtUtc { get; set; }
    public string? Scopes { get; set; }
    public IntegrationStatus Status { get; set; }
    public string? HealthMessage { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastHealthCheckedAt { get; set; }

    public Workspace Workspace { get; set; } = default!;
    public User User { get; set; } = default!;
}
