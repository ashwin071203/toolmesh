using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IAgentExecutionEngine
{
    Task<string> ExecuteAsync(
        AgentProfile profile,
        Guid userId,
        Guid workspaceId,
        string task,
        IReadOnlyList<AgentConversationMessage> history,
        Func<AgentExecutionPlan, CancellationToken, Task> planUpdated,
        Func<AgentExecutionStep, CancellationToken, Task> stepUpdated,
        Func<string, CancellationToken, Task> responseChunkUpdated,
        string? savedPlanJson,
        IReadOnlyList<AgentExecutionStep> persistedSteps,
        CancellationToken cancellationToken);
}
