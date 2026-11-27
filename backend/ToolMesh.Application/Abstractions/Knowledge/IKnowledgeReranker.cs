namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeReranker
{
    Task<IReadOnlyList<KnowledgeSearchHit>> RerankAsync(
        string query,
        IReadOnlyList<KnowledgeSearchHit> candidates,
        int limit,
        CancellationToken cancellationToken);
}
