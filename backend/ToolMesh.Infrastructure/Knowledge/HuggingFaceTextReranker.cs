using System.Net.Http.Json;
using System.Text.Json;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class HuggingFaceTextReranker(HttpClient httpClient) : IKnowledgeReranker
{
    public async Task<IReadOnlyList<KnowledgeSearchHit>> RerankAsync(
        string query,
        IReadOnlyList<KnowledgeSearchHit> candidates,
        int limit,
        CancellationToken cancellationToken)
    {
        if (candidates.Count == 0 || limit <= 0)
        {
            return [];
        }

        RerankResult[]? rankings;
        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                "rerank",
                new
                {
                    query,
                    texts = candidates.Select(candidate =>
                        $"{candidate.DocumentName}\n{candidate.Excerpt}").ToArray(),
                    raw_scores = false
                },
                cancellationToken);
            response.EnsureSuccessStatusCode();
            rankings = await response.Content.ReadFromJsonAsync<RerankResult[]>(
                cancellationToken: cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new IOException("The configured knowledge reranker is unavailable.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException("The configured knowledge reranker timed out.", exception);
        }
        catch (JsonException exception)
        {
            throw new IOException("The knowledge reranker returned invalid data.", exception);
        }

        if (rankings is null ||
            rankings.Length != candidates.Count ||
            rankings.Any(ranking =>
                ranking.Index < 0 ||
                ranking.Index >= candidates.Count ||
                !double.IsFinite(ranking.Score)) ||
            rankings.Select(ranking => ranking.Index).Distinct().Count() != candidates.Count)
        {
            throw new IOException("The knowledge reranker returned an invalid ranking.");
        }

        return rankings
            .OrderByDescending(ranking => ranking.Score)
            .Take(limit)
            .Select(ranking => candidates[ranking.Index])
            .ToArray();
    }

    private readonly record struct RerankResult(int Index, double Score);
}
