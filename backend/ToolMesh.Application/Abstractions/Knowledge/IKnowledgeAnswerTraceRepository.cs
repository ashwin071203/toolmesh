using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeAnswerTraceRepository
{
    Task<IReadOnlyList<KnowledgeRetrievalTrace>> ListRecentAsync(
        Guid workspaceId,
        Guid userId,
        int limit,
        CancellationToken cancellationToken);

    Task<Guid> RecordAsync(
        Guid workspaceId,
        Guid userId,
        bool isGrounded,
        string resultCode,
        IReadOnlyList<KnowledgeRetrievalTraceCitation> citations,
        CancellationToken cancellationToken);
}
