namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeRagEvaluationService
{
    Task<KnowledgeRagEvaluationDto> RunAsync(
        Guid userId,
        Guid workspaceId,
        RunKnowledgeRagEvaluationRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeRagEvaluationDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        int limit,
        CancellationToken cancellationToken);
}
