namespace ToolMesh.Application;

public sealed record KnowledgeRagEvaluationCaseRequest(
    string Query,
    IReadOnlyList<Guid> RelevantDocumentIds);

public sealed record RunKnowledgeRagEvaluationRequest(
    IReadOnlyList<KnowledgeRagEvaluationCaseRequest> Cases);

public sealed record KnowledgeRagEvaluationCaseResultDto(
    string Query,
    IReadOnlyList<Guid> RelevantDocumentIds,
    IReadOnlyList<Guid> RetrievedDocumentIds,
    double ContextPrecisionAtK,
    double ContextRecallAtK,
    double ReciprocalRank,
    double CitationPrecision,
    double CitationRecall,
    bool GroundedAnswer);

public sealed record KnowledgeRagEvaluationDto(
    Guid Id,
    DateTime CreatedAtUtc,
    int CaseCount,
    double ContextPrecisionAtK,
    double ContextRecallAtK,
    double MeanReciprocalRank,
    double CitationPrecision,
    double CitationRecall,
    double GroundedAnswerRate,
    IReadOnlyList<KnowledgeRagEvaluationCaseResultDto> Cases);
