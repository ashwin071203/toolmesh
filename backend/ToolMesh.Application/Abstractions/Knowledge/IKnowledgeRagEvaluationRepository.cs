using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeRagEvaluationRepository
{
    Task<KnowledgeRagEvaluation> AddAsync(
        KnowledgeRagEvaluation evaluation,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeRagEvaluation>> ListAsync(
        Guid workspaceId,
        int limit,
        CancellationToken cancellationToken);
}
