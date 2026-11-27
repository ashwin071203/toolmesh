namespace ToolMesh.Domain;

using ToolMesh.Domain.Enums;

public sealed class McpInvocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid ClientId { get; set; }
    public Guid ToolId { get; set; }
    public string ToolName { get; set; } = string.Empty;
    public McpToolRiskLevel RiskLevel { get; set; }
    public bool Succeeded { get; set; }
    public string? ResultSummary { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
    public int DurationMilliseconds { get; set; }
}
