using System.Net.Http.Json;
using System.Text.Json;
using Pgvector;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class SentenceTransformerEmbeddingGenerator(
    HttpClient httpClient,
    KnowledgeEmbeddingOptions options) : ITextEmbeddingGenerator
{
    private const int MaximumBatchSize = 32;

    public string ModelId => options.ModelId;
    public int Dimensions => options.Dimensions;

    public async Task<IReadOnlyList<Vector>> GenerateAsync(
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken)
    {
        if (texts.Count == 0)
        {
            return [];
        }

        var vectors = new List<Vector>(texts.Count);
        for (var start = 0; start < texts.Count; start += MaximumBatchSize)
        {
            var batch = texts.Skip(start).Take(MaximumBatchSize).ToArray();
            float[][]? values;
            try
            {
                values = IsCloudflare
                    ? await EmbedWithCloudflareAsync(batch, cancellationToken)
                    : await EmbedWithTextEmbeddingsInferenceAsync(batch, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                throw new IOException(
                    $"The configured embedding model '{ModelId}' is unavailable from the sentence-transformer service.",
                    exception);
            }
            catch (JsonException exception)
            {
                throw new IOException(
                    $"The configured embedding model '{ModelId}' returned invalid data from the sentence-transformer service.",
                    exception);
            }

            if (values is null || values.Length != batch.Length)
            {
                throw new IOException(
                    $"The configured embedding model '{ModelId}' returned an unexpected batch size.");
            }

            foreach (var value in values)
            {
                if (value.Length != Dimensions || value.Any(component => !float.IsFinite(component)))
                {
                    throw new IOException(
                        $"The configured embedding model '{ModelId}' returned a vector with an invalid dimension or value.");
                }

                vectors.Add(new Vector(value));
            }
        }

        return vectors;
    }

    private bool IsCloudflare =>
        string.Equals(options.Protocol, "cloudflare", StringComparison.OrdinalIgnoreCase);

    private async Task<float[][]?> EmbedWithTextEmbeddingsInferenceAsync(
        string[] batch,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "embed",
            // Small sentence-transformer models accept a limited number of tokens
            // (256 for all-MiniLM-L6-v2). Truncating keeps an unusually dense chunk
            // (code, tables, URLs) from failing the whole document; chunking keeps
            // ordinary prose well under the limit so nothing meaningful is dropped.
            new { inputs = batch, truncate = true },
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<float[][]>(
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Cloudflare Workers AI: POST {endpoint}{modelId} with {"text":[...]} returns
    /// {"result":{"data":[[...]]}}. The endpoint is .../accounts/{accountId}/ai/run/.
    /// </summary>
    private async Task<float[][]?> EmbedWithCloudflareAsync(
        string[] batch,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient.PostAsJsonAsync(
            ModelId,
            new { text = batch },
            cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<CloudflareEmbeddingResponse>(
            cancellationToken: cancellationToken);
        return result?.Result?.Data;
    }

    private sealed record CloudflareEmbeddingResponse(CloudflareEmbeddingResult? Result);

    private sealed record CloudflareEmbeddingResult(float[][]? Data);
}
