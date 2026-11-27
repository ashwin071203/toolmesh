namespace ToolMesh.Domain;

public sealed class ApprovalRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid PolicyId { get; set; }
    public int PolicyVersion { get; set; }
    public Guid RequestedByUserId { get; set; }
    public Guid? AgentProfileId { get; set; }
    public Guid? ExecutionId { get; set; }
    public Guid? ExecutionStepId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string ToolIdentifier { get; set; } = string.Empty;
    public string TargetResource { get; set; } = string.Empty;
    public string RiskLevel { get; set; } = string.Empty;
    public string ArgumentsEncrypted { get; set; } = string.Empty;
    public string ArgumentsRedacted { get; set; } = string.Empty;
    public string ExpectedEffect { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string OperationHash { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public ICollection<ApprovalDecision> Decisions { get; set; } = new List<ApprovalDecision>();
}
