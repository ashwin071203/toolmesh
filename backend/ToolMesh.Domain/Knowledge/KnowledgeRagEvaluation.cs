namespace ToolMesh.Domain;

public sealed class KnowledgeRagEvaluation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public int CaseCount { get; set; }
    public double ContextPrecisionAtK { get; set; }
    public double ContextRecallAtK { get; set; }
    public double MeanReciprocalRank { get; set; }
    public double CitationPrecision { get; set; }
    public double CitationRecall { get; set; }
    public double GroundedAnswerRate { get; set; }
    public string CaseResultsJson { get; set; } = "[]";
}
