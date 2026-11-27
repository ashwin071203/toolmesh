namespace ToolMesh.Domain;

public sealed class AgentExecutionStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ExecutionId { get; set; }
    public int Sequence { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? ToolName { get; set; }
    public string Status { get; set; } = "Pending";
    public string? ResultSummary { get; set; }
    public string? ErrorCode { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}
