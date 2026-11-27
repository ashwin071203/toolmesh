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
                using var response = await httpClient.PostAsJsonAsync(
                    "embed",
                    // Small sentence-transformer models accept a limited number of tokens
                    // (256 for all-MiniLM-L6-v2). Truncating keeps an unusually dense chunk
                    // (code, tables, URLs) from failing the whole document; chunking keeps
                    // ordinary prose well under the limit so nothing meaningful is dropped.
                    new { inputs = batch, truncate = true },
                    cancellationToken);
                response.EnsureSuccessStatusCode();
                values = await response.Content.ReadFromJsonAsync<float[][]>(
                    cancellationToken: cancellationToken);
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
}
