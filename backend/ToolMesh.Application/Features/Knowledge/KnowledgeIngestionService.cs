using System.Diagnostics;
using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;
using ToolMesh.Domain;

namespace ToolMesh.Application;

public sealed class KnowledgeIngestionService(
    IKnowledgeRepository knowledgeRepository,
    IObjectStorage objectStorage,
    IDocumentTextExtractor textExtractor,
    ITextEmbeddingGenerator embeddingGenerator,
    IAuditRepository auditRepository,
    IWorkspaceNotificationPublisher? notificationPublisher = null) : IKnowledgeIngestionService
{
    private const int MaximumAttempts = 5;
    public const int MaximumExtractedTextCharacters = 2_000_000;
    // Roughly 200 tokens of English prose: inside the 256-token input window of
    // compact embedding models, and focused enough for precise citations.
    private const int MaximumChunkLength = 800;
    private const int ChunkOverlap = 120;
    private static readonly TimeSpan JobLease = TimeSpan.FromMinutes(5);

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var job = await knowledgeRepository.ClaimNextJobAsync(
            now,
            now.Add(JobLease),
            cancellationToken);
        if (job is null)
        {
            return false;
        }

        var startedTimestamp = Stopwatch.GetTimestamp();
        var document = await knowledgeRepository.GetDocumentByIdAsync(
            job.WorkspaceId,
            job.DocumentId,
            cancellationToken);
        if (document is null)
        {
            await knowledgeRepository.FailJobAsync(
                job.Id,
                "The source document no longer exists.",
                null,
                MaximumAttempts,
                cancellationToken);
            await RecordAuditAsync(
                job,
                actorUserId: null,
                "DocumentIngestionFailed",
                "DocumentMissing",
                "Failed");
            RecordIngestionOutcome("failed", startedTimestamp);
            return true;
        }

        await PublishNotificationAsync(job, document.UploadedByUserId, "Processing");
        try
        {
            await using var stream = await objectStorage.OpenReadAsync(
                $"workspaces/{job.WorkspaceId:D}/documents/{job.DocumentId:D}",
                cancellationToken);
            try
            {
                var extractedText = textExtractor.Extract(document.ContentType, stream);
                if (extractedText.Length > MaximumExtractedTextCharacters)
                {
                    throw new DocumentTextExtractionException(
                        "The extracted document text exceeds the 2,000,000-character processing limit.");
                }

                var text = NormalizeText(extractedText);
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new DocumentTextExtractionException("The document contains no extractable text.");
                }

                var chunks = CreateChunks(job, text).ToArray();
                var embeddings = await embeddingGenerator.GenerateAsync(
                    chunks.Select(chunk => chunk.Content).ToArray(),
                    cancellationToken);
                if (embeddings.Count != chunks.Length ||
                    embeddings.Any(embedding => embedding.Memory.Length != embeddingGenerator.Dimensions))
                {
                    throw new IOException("The embedding service returned invalid document vectors.");
                }

                for (var index = 0; index < chunks.Length; index++)
                {
                    chunks[index].Embedding = embeddings[index];
                }

                await knowledgeRepository.CompleteJobAsync(
                    job.Id,
                    chunks,
                    DateTime.UtcNow,
                    cancellationToken);
                await RecordAuditAsync(
                    job,
                    document.UploadedByUserId,
                    "DocumentIndexed",
                    failureClassification: null,
                    outcome: "Indexed");
                await PublishNotificationAsync(job, document.UploadedByUserId, "Indexed");
                RecordIngestionOutcome("indexed", startedTimestamp);
            }
            catch (DocumentTextExtractionException exception)
            {
                await knowledgeRepository.FailJobAsync(
                    job.Id,
                    exception.Message,
                    null,
                    MaximumAttempts,
                    cancellationToken);
                await RecordAuditAsync(
                    job,
                    document.UploadedByUserId,
                    "DocumentIngestionFailed",
                    "ExtractionFailed",
                    "Failed");
                await PublishNotificationAsync(job, document.UploadedByUserId, "Failed");
                RecordIngestionOutcome("failed", startedTimestamp);
                return true;
            }
        }
        catch (IOException)
        {
            var delay = TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, job.AttemptCount)));
            var retryAtUtc = DateTime.UtcNow.Add(delay);
            await knowledgeRepository.FailJobAsync(
                job.Id,
                "A required storage or embedding service is temporarily unavailable.",
                retryAtUtc,
                MaximumAttempts,
                cancellationToken);
            var retryScheduled = job.AttemptCount < MaximumAttempts;
            await RecordAuditAsync(
                job,
                document.UploadedByUserId,
                "DocumentIngestionFailed",
                "DependencyUnavailable",
                retryScheduled ? "RetryScheduled" : "Failed");
            await PublishNotificationAsync(
                job,
                document.UploadedByUserId,
                retryScheduled ? "RetryScheduled" : "Failed");
            RecordIngestionOutcome(
                retryScheduled ? "retry_scheduled" : "failed",
                startedTimestamp);
        }

        return true;
    }

    private static void RecordIngestionOutcome(string outcome, long startedTimestamp) =>
        ToolMeshTelemetry.RecordDocumentIngestion(
            outcome,
            Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds);

    private Task PublishNotificationAsync(
        KnowledgeIngestionJob job,
        Guid recipientUserId,
        string status) =>
        notificationPublisher?.PublishAsync(
            new WorkspaceNotification(
                job.WorkspaceId,
                "DocumentProcessing",
                job.DocumentId,
                status,
                DateTime.UtcNow),
            recipientUserId,
            notifyWorkspaceAdministrators: false,
            CancellationToken.None) ?? Task.CompletedTask;

    private Task RecordAuditAsync(
        KnowledgeIngestionJob job,
        Guid? actorUserId,
        string action,
        string? failureClassification,
        string outcome) =>
        auditRepository.AddAsync(
            new AuditEvent
            {
                WorkspaceId = job.WorkspaceId,
                ActorUserId = actorUserId,
                EventType = "KnowledgeDocument",
                Action = action,
                TargetType = "KnowledgeDocument",
                TargetResource = job.DocumentId.ToString("D"),
                Operation = "Index",
                Outcome = outcome,
                FailureClassification = failureClassification,
                RedactedDetailsJson = JsonSerializer.Serialize(new
                {
                    job.Id,
                    job.AttemptCount,
                }),
                CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
                OccurredAtUtc = DateTime.UtcNow,
            },
            CancellationToken.None);

    private static string NormalizeText(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

    private static IReadOnlyList<KnowledgeDocumentChunk> CreateChunks(
        KnowledgeIngestionJob job,
        string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var chunks = new List<KnowledgeDocumentChunk>();
        var start = 0;
        while (start < text.Length)
        {
            var end = Math.Min(start + MaximumChunkLength, text.Length);
            if (end < text.Length)
            {
                var paragraphBreak = text.LastIndexOf('\n', end - 1, end - start);
                if (paragraphBreak > start + MaximumChunkLength / 2)
                {
                    end = paragraphBreak + 1;
                }
                else
                {
                    var wordBreak = text.LastIndexOf(' ', end - 1, end - start);
                    if (wordBreak > start + MaximumChunkLength / 2)
                    {
                        end = wordBreak + 1;
                    }
                }
            }

            var content = text[start..end].Trim();
            if (content.Length > 0)
            {
                chunks.Add(new KnowledgeDocumentChunk
                {
                    WorkspaceId = job.WorkspaceId,
                    DocumentId = job.DocumentId,
                    Ordinal = chunks.Count,
                    Content = content,
                });
            }

            start = end >= text.Length
                ? text.Length
                : Math.Max(start + 1, end - ChunkOverlap);
        }

        return chunks;
    }
}
