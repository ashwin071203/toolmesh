namespace ToolMesh.Domain;

using ToolMesh.Domain.Enums;

public sealed class McpServer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public string TransportType { get; set; } = "streamable-http";
    public string AuthType { get; set; } = "bearer";
    public string? AuthTokenEncrypted { get; set; }
    public bool IsEnabled { get; set; } = true;
    public McpServerStatus Status { get; set; } = McpServerStatus.Offline;
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastHeartbeatAt { get; set; }

    public Workspace Workspace { get; set; } = default!;
    public User CreatedByUser { get; set; } = default!;
    public ICollection<McpTool> Tools { get; set; } = new List<McpTool>();
    public ICollection<McpDiscoveryRun> DiscoveryRuns { get; set; } = new List<McpDiscoveryRun>();
}
