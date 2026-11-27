namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeAnswerService
{
    Task<KnowledgeAnswerDto> AskAsync(
        Guid userId,
        Guid workspaceId,
        string question,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null);

    Task<IReadOnlyList<KnowledgeRetrievalTraceDto>> ListRecentTracesAsync(
        Guid userId,
        Guid workspaceId,
        int limit,
        CancellationToken cancellationToken);
}

public interface IKnowledgeAnswerGenerator
{
    Task<string> GenerateAsync(
        string question,
        IReadOnlyList<KnowledgeCitationDto> citations,
        CancellationToken cancellationToken);

    /// <summary>
    /// Asks the model once more after its answer was rejected for missing or malformed
    /// citations. The retry is still subject to the same citation and evidence checks.
    /// </summary>
    Task<string> RegenerateWithCitationsAsync(
        string question,
        IReadOnlyList<KnowledgeCitationDto> citations,
        string rejectedAnswer,
        CancellationToken cancellationToken) =>
        GenerateAsync(question, citations, cancellationToken);

    Task<bool> VerifyEvidenceAsync(
        string question,
        string answer,
        IReadOnlyList<KnowledgeCitationDto> citations,
        CancellationToken cancellationToken);
}

public interface IKnowledgeQueryPlanner
{
    Task<IReadOnlyList<string>> PlanRefinementsAsync(
        string question,
        IReadOnlyList<KnowledgeSearchHit> initialResults,
        int maximumQueries,
        CancellationToken cancellationToken);
}
