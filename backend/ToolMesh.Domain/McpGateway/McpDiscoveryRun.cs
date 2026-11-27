namespace ToolMesh.Domain;

public sealed class McpDiscoveryRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid ServerId { get; set; }
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
    public bool Succeeded { get; set; }
    public int DiscoveredToolCount { get; set; }
    public string? ErrorMessage { get; set; }
}
