namespace ToolMesh.Application;

public sealed record AgentProfileDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string Description,
    string Instructions,
    string ModelProvider,
    string ModelName,
    IReadOnlyList<string> AllowedToolNames,
    IReadOnlyList<Guid>? AllowedKnowledgeSourceIds,
    double Temperature,
    int MaximumTokens,
    int MaximumToolCalls,
    int MaximumIterations,
    int ExecutionTimeoutSeconds,
    bool IsEnabled,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record SaveAgentProfileRequest(
    string Name,
    string Description,
    string Instructions,
    string ModelProvider,
    string ModelName,
    double Temperature,
    int MaximumTokens,
    int MaximumToolCalls,
    int MaximumIterations,
    int ExecutionTimeoutSeconds,
    bool IsEnabled,
    IReadOnlyList<string>? AllowedToolNames = null,
    IReadOnlyList<Guid>? AllowedKnowledgeSourceIds = null);
