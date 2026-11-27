namespace ToolMesh.Application;

public sealed record SaveApprovalPolicyRequest(
    string Name,
    string Provider,
    string Operation,
    string MinimumRiskLevel,
    bool IsEnabled);

public sealed record ApprovalPolicyDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string Provider,
    string Operation,
    string MinimumRiskLevel,
    int Version,
    bool IsEnabled,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record CreateApprovalRequest(
    string Provider,
    string Operation,
    string ToolIdentifier,
    string TargetResource,
    string RiskLevel,
    string ArgumentsJson,
    string ExpectedEffect,
    string Reason,
    Guid? AgentProfileId = null,
    Guid? ExecutionId = null,
    Guid? ExecutionStepId = null);

public sealed record ApprovalDecisionDto(
    Guid Id,
    Guid DecidedByUserId,
    string Decision,
    string? Comment,
    string OperationHashVerified,
    DateTime DecidedAtUtc);

public sealed record ApprovalRequestDto(
    Guid Id,
    Guid WorkspaceId,
    Guid PolicyId,
    int PolicyVersion,
    Guid RequestedByUserId,
    Guid? AgentProfileId,
    Guid? ExecutionId,
    Guid? ExecutionStepId,
    string Provider,
    string Operation,
    string ToolIdentifier,
    string TargetResource,
    string RiskLevel,
    string ArgumentsRedacted,
    string ExpectedEffect,
    string Reason,
    string OperationHash,
    string Status,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    IReadOnlyList<ApprovalDecisionDto> Decisions);

public sealed record DecideApprovalRequest(string Decision, string? Comment);
