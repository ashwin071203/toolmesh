namespace ToolMesh.Application;

public sealed record AuditQueryRequest(
    int Page = 1,
    int PageSize = 50,
    Guid? ActorUserId = null,
    string? EventType = null,
    string? Action = null,
    string? CorrelationId = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null);

public sealed record AuditEventFilter(
    Guid WorkspaceId,
    Guid? ActorUserId,
    string? EventType,
    string? Action,
    string? CorrelationId,
    DateTime? FromUtc,
    DateTime? ToUtc);

public sealed record AuditEventDto(
    Guid Id,
    Guid WorkspaceId,
    Guid? ActorUserId,
    Guid? McpClientId,
    Guid? AgentProfileId,
    Guid? ExecutionId,
    Guid? ConversationId,
    string EventType,
    string Action,
    string TargetType,
    string? TargetResource,
    string? Provider,
    string? Operation,
    string? ToolIdentifier,
    string RedactedArgumentsJson,
    string RetrievedSourceReferencesJson,
    string? PolicyDecision,
    Guid? ApprovalRequestId,
    int? PolicyVersion,
    string Outcome,
    string? FailureClassification,
    string RedactedDetailsJson,
    string CorrelationId,
    DateTime OccurredAtUtc);

public sealed record AuditEventPageDto(
    IReadOnlyList<AuditEventDto> Items,
    long TotalCount,
    int Page,
    int PageSize);
