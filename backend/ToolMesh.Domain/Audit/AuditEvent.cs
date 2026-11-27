namespace ToolMesh.Domain;

public sealed class AuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid? ActorUserId { get; set; }
    public Guid? McpClientId { get; set; }
    public Guid? AgentProfileId { get; set; }
    public Guid? ExecutionId { get; set; }
    public Guid? ConversationId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string? TargetResource { get; set; }
    public string? Provider { get; set; }
    public string? Operation { get; set; }
    public string? ToolIdentifier { get; set; }
    public string RedactedArgumentsJson { get; set; } = "{}";
    public string RetrievedSourceReferencesJson { get; set; } = "[]";
    public string? PolicyDecision { get; set; }
    public Guid? ApprovalRequestId { get; set; }
    public int? PolicyVersion { get; set; }
    public string Outcome { get; set; } = string.Empty;
    public string? FailureClassification { get; set; }
    public string RedactedDetailsJson { get; set; } = "{}";
    public string CorrelationId { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
