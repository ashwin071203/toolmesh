namespace ToolMesh.Application;

public sealed record CreateAgentConversationRequest(Guid AgentProfileId, string? Title);

public sealed record SendAgentMessageRequest(string Content);

public sealed record AgentConversationSummaryDto(
    Guid Id,
    Guid WorkspaceId,
    Guid AgentProfileId,
    string AgentProfileName,
    string Title,
    Guid? ActiveExecutionId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record AgentConversationMessageDto(
    Guid Id,
    Guid? ExecutionId,
    string Role,
    string Content,
    DateTime CreatedAtUtc);

public sealed record AgentExecutionStepDto(
    Guid Id,
    int Sequence,
    string OperationType,
    string Description,
    string? ToolName,
    string Status,
    string? ResultSummary,
    string? ErrorCode,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record AgentExecutionDto(
    Guid Id,
    Guid ConversationId,
    string TaskDescription,
    string Status,
    string PlanSummaryJson,
    string? Result,
    string? ErrorCode,
    DateTime CreatedAtUtc,
    DateTime StartedAtUtc,
    DateTime? CompletedAtUtc,
    bool CanResume,
    int RecoveryAttempts,
    DateTime? RecoveryAvailableAtUtc,
    IReadOnlyList<AgentExecutionStepDto> Steps);

public sealed record AgentExecutionPlan(string SummaryJson, string SerializedPlanJson);

public sealed record AgentExecutionStatusUpdate(
    Guid UserId,
    Guid WorkspaceId,
    Guid ConversationId,
    Guid ExecutionId,
    string Status,
    DateTime UpdatedAtUtc);

public sealed record AgentExecutionResponseChunk(
    Guid UserId,
    Guid WorkspaceId,
    Guid ConversationId,
    Guid ExecutionId,
    string Content);

public sealed record AgentConversationDetailDto(
    AgentConversationSummaryDto Conversation,
    IReadOnlyList<AgentConversationMessageDto> Messages,
    IReadOnlyList<AgentExecutionDto> Executions);
