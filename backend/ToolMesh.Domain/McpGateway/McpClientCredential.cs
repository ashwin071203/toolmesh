namespace ToolMesh.Domain;

public sealed class McpClientCredential
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public string SecretHash { get; set; } = string.Empty;
    public string Scheme { get; set; } = "mcp-client-secret";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    public McpClient Client { get; set; } = default!;
}
