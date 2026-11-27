using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public sealed record AgentToolDescription(
    string Name,
    string Description,
    string InputSchema);

public sealed record AgentToolResult(
    string Name,
    string Content);

public interface IAgentToolExecutor
{
    Task<IReadOnlyList<AgentToolDescription>> ListAuthorizedToolsAsync(
        Guid userId,
        Guid workspaceId,
        AgentProfile profile,
        CancellationToken cancellationToken);

    Task<AgentToolResult> InvokeReadOnlyAsync(
        Guid userId,
        Guid workspaceId,
        AgentProfile profile,
        string toolName,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken);
}
