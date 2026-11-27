namespace ToolMesh.Domain;

using ToolMesh.Domain.Enums;

public sealed class McpClient
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string AllowedScopes { get; set; } = "workspace:read,tool:invoke";
    public McpClientStatus Status { get; set; } = McpClientStatus.Active;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }

    public Workspace Workspace { get; set; } = default!;
    public User CreatedByUser { get; set; } = default!;
    public ICollection<McpClientCredential> Credentials { get; set; } = new List<McpClientCredential>();
}
