namespace ToolMesh.Domain;

using ToolMesh.Domain.Enums;

public sealed class McpTool
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid ServerId { get; set; }
    public Guid? IntegrationId { get; set; }
    public string Provider { get; set; } = "ToolMesh";
    public string ToolName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string InputSchema { get; set; } = "{}";
    public string OutputSchema { get; set; } = "{}";
    public string RequiredPermissions { get; set; } = "workspace:read";
    public McpToolRiskLevel RiskLevel { get; set; } = McpToolRiskLevel.ReadOnly;
    public bool Enabled { get; set; } = true;
    public DateTime DiscoveredAt { get; set; } = DateTime.UtcNow;
    public string Version { get; set; } = "1.0.0";
    public string HandlerReference { get; set; } = string.Empty;

    public McpServer Server { get; set; } = default!;
    public Workspace Workspace { get; set; } = default!;
    public ICollection<McpInvocation> Invocations { get; set; } = new List<McpInvocation>();
}
