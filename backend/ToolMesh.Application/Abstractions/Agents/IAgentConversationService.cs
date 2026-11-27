namespace ToolMesh.Application.Interfaces;

using ToolMesh.Application;

public interface IAgentConversationService
{
    Task<IReadOnlyList<AgentConversationSummaryDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<AgentConversationDetailDto> CreateAsync(
        Guid userId,
        Guid workspaceId,
        CreateAgentConversationRequest request,
        CancellationToken cancellationToken);

    Task<AgentConversationDetailDto> GetAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken);

    Task<AgentConversationDetailDto> SendAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        string content,
        CancellationToken cancellationToken);

    Task<AgentConversationDetailDto> ResumeAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        Guid executionId,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken);
}
