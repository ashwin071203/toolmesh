namespace ToolMesh.Domain;

public sealed class AgentExecution
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public Guid AgentProfileId { get; set; }
    public string TaskDescription { get; set; } = string.Empty;
    public const int MaximumRecoveryAttempts = 3;

    public string Status { get; set; } = "Pending";
    public string PlanSummaryJson { get; set; } = "[]";
    public string? ExecutionPlanEncrypted { get; set; }
    public int RecoveryAttempts { get; set; }
    public DateTime? RecoveryAvailableAtUtc { get; set; }
    public string? Result { get; set;}
    public string? ErrorCode { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
}
