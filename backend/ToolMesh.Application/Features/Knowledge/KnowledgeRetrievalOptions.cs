namespace ToolMesh.Application;

public sealed class KnowledgeRetrievalOptions
{
    public int CandidateMultiplier { get; set; } = 2;
    public int ReciprocalRankConstant { get; set; } = 60;
    public double KeywordWeight { get; set; } = 1;
    public double SemanticWeight { get; set; } = 1;
    public int MinimumResultsBeforeRefinement { get; set; } = 4;
    public int MaximumRefinementQueries { get; set; } = 2;
    public bool EnableReranking { get; set; }

    /// <summary>
    /// Character budget for the evidence excerpts sent to the answer model. Lower it for
    /// hosted models with small tokens-per-minute limits.
    /// </summary>
    public int MaximumContextCharacters { get; set; } = 8_000;
}
