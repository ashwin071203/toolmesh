using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;

namespace ToolMesh.Application;

public sealed class KnowledgeRagEvaluationService(
    IKnowledgeService knowledgeService,
    IKnowledgeAnswerService knowledgeAnswerService,
    IKnowledgeRagEvaluationRepository evaluationRepository,
    IWorkspaceRepository workspaceRepository) : IKnowledgeRagEvaluationService
{
    private const int MaximumCaseCount = 20;
    private const int MaximumListSize = 50;

    public async Task<KnowledgeRagEvaluationDto> RunAsync(
        Guid userId,
        Guid workspaceId,
        RunKnowledgeRagEvaluationRequest request,
        CancellationToken cancellationToken)
    {
        await RequireMembershipAsync(userId, workspaceId, cancellationToken);
        if (request.Cases.Count is < 1 or > MaximumCaseCount)
        {
            throw new KnowledgeValidationException(
                $"Evaluation case count must be between 1 and {MaximumCaseCount}.");
        }

        var results = new List<KnowledgeRagEvaluationCaseResultDto>(request.Cases.Count);
        foreach (var evaluationCase in request.Cases)
        {
            var query = evaluationCase.Query?.Trim() ?? string.Empty;
            if (query.Length is < 2 or > 200)
            {
                throw new KnowledgeValidationException(
                    "Each evaluation query must be between 2 and 200 characters.");
            }
            if (evaluationCase.RelevantDocumentIds.Count == 0)
            {
                throw new KnowledgeValidationException(
                    "Each evaluation case must include at least one relevant document.");
            }

            var hits = await knowledgeService.SearchAsync(
                userId,
                workspaceId,
                query,
                category: null,
                limit: 10,
                cancellationToken);
            var answer = await knowledgeAnswerService.AskAsync(
                userId,
                workspaceId,
                query,
                cancellationToken);

            var relevant = evaluationCase.RelevantDocumentIds.Distinct().ToArray();
            var retrieved = hits.Select(hit => hit.DocumentId).Distinct().Take(10).ToArray();
            var precision = retrieved.Length == 0
                ? 0
                : retrieved.Count(relevant.Contains) / (double)retrieved.Length;
            var recall = relevant.Length == 0
                ? 0
                : retrieved.Count(relevant.Contains) / (double)relevant.Length;
            var firstRelevantRank = Array.FindIndex(retrieved, relevant.Contains);
            var reciprocalRank = firstRelevantRank < 0 ? 0 : 1d / (firstRelevantRank + 1);
            var citedDocumentIds = answer.Citations.Select(citation => citation.DocumentId).Distinct().ToArray();
            var citationPrecision = citedDocumentIds.Length == 0
                ? 0
                : citedDocumentIds.Count(relevant.Contains) / (double)citedDocumentIds.Length;
            var citationRecall = relevant.Length == 0
                ? 0
                : citedDocumentIds.Count(relevant.Contains) / (double)relevant.Length;

            results.Add(new KnowledgeRagEvaluationCaseResultDto(
                query,
                relevant,
                retrieved,
                precision,
                recall,
                reciprocalRank,
                citationPrecision,
                citationRecall,
                answer.IsGrounded));
        }

        var evaluation = new KnowledgeRagEvaluation
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            CaseCount = results.Count,
            ContextPrecisionAtK = Mean(results.Select(result => result.ContextPrecisionAtK)),
            ContextRecallAtK = Mean(results.Select(result => result.ContextRecallAtK)),
            MeanReciprocalRank = Mean(results.Select(result => result.ReciprocalRank)),
            CitationPrecision = Mean(results.Select(result => result.CitationPrecision)),
            CitationRecall = Mean(results.Select(result => result.CitationRecall)),
            GroundedAnswerRate = Mean(results.Select(result => result.GroundedAnswer ? 1d : 0d)),
            CaseResultsJson = JsonSerializer.Serialize(results)
        };
        await evaluationRepository.AddAsync(evaluation, cancellationToken);
        return Map(evaluation);
    }

    public async Task<IReadOnlyList<KnowledgeRagEvaluationDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        int limit,
        CancellationToken cancellationToken)
    {
        await RequireMembershipAsync(userId, workspaceId, cancellationToken);
        if (limit is < 1 or > MaximumListSize)
        {
            throw new KnowledgeValidationException(
                $"Evaluation limit must be between 1 and {MaximumListSize}.");
        }
        var evaluations = await evaluationRepository.ListAsync(workspaceId, limit, cancellationToken);
        return evaluations.Select(Map).ToArray();
    }

    private async Task RequireMembershipAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var membership = await workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken);
        if (membership is null)
        {
            throw new UnauthorizedAccessException("You are not a member of this workspace.");
        }
    }

    private static double Mean(IEnumerable<double> values)
    {
        var materialized = values.ToArray();
        return materialized.Length == 0 ? 0 : materialized.Average();
    }

    private static KnowledgeRagEvaluationDto Map(KnowledgeRagEvaluation evaluation)
    {
        var cases = JsonSerializer.Deserialize<IReadOnlyList<KnowledgeRagEvaluationCaseResultDto>>(
            evaluation.CaseResultsJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                PropertyNameCaseInsensitive = true
            }) ?? [];
        return new KnowledgeRagEvaluationDto(
            evaluation.Id,
            evaluation.CreatedAtUtc,
            evaluation.CaseCount,
            evaluation.ContextPrecisionAtK,
            evaluation.ContextRecallAtK,
            evaluation.MeanReciprocalRank,
            evaluation.CitationPrecision,
            evaluation.CitationRecall,
            evaluation.GroundedAnswerRate,
            cases);
    }
}
