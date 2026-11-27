using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IAgentConversationRepository
{
    Task<IReadOnlyList<AgentConversation>> ListAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken);

    Task<AgentConversation?> GetAsync(
        Guid workspaceId,
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken);

    Task<AgentExecution?> GetExecutionAsync(
        Guid conversationId,
        Guid executionId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AgentConversationMessage>> ListMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AgentExecution>> ListExecutionsAsync(
        Guid conversationId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AgentExecutionStep>> ListStepsAsync(
        Guid executionId,
        CancellationToken cancellationToken);

    Task AddConversationAsync(AgentConversation conversation, CancellationToken cancellationToken);

    Task DeleteConversationAsync(AgentConversation conversation, CancellationToken cancellationToken);

    Task<bool> TryStartExecutionAsync(
        AgentConversation conversation,
        AgentConversationMessage userMessage,
        AgentExecution execution,
        CancellationToken cancellationToken);

    Task<bool> TryResumeExecutionAsync(
        AgentConversation conversation,
        AgentExecution execution,
        DateTime resumedAtUtc,
        CancellationToken cancellationToken);

    Task AddMessageAsync(AgentConversationMessage message, CancellationToken cancellationToken);

    Task UpdateExecutionAsync(AgentExecution execution, CancellationToken cancellationToken);

    Task AddOrUpdateStepAsync(AgentExecutionStep step, CancellationToken cancellationToken);

    Task CompleteExecutionAsync(
        AgentConversation conversation,
        AgentExecution execution,
        AgentConversationMessage assistantMessage,
        CancellationToken cancellationToken);

    Task<int> RecoverInterruptedExecutionsAsync(
        DateTime staleBeforeUtc,
        DateTime recoveredAtUtc,
        CancellationToken cancellationToken);
}
