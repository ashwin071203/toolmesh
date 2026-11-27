namespace ToolMesh.Domain;

public sealed class ApprovalDecision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ApprovalRequestId { get; set; }
    public Guid DecidedByUserId { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public string OperationHashVerified { get; set; } = string.Empty;
    public DateTime DecidedAtUtc { get; set; } = DateTime.UtcNow;
}
