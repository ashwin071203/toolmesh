using ToolMesh.Domain;
using Pgvector;

namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeRepository
{
    Task AddDocumentAsync(
        KnowledgeDocument document,
        KnowledgeIngestionJob ingestionJob,
        CancellationToken cancellationToken);

    Task<KnowledgeDocument?> GetCurrentSourceDocumentAsync(
        Guid sourceId,
        string sourceRecordId,
        CancellationToken cancellationToken);

    Task AddSourceAsync(KnowledgeSource source, CancellationToken cancellationToken);

    Task<KnowledgeSource?> GetSourceByIdAsync(
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken);

    Task<KnowledgeSource?> GetSourceByConnectionAsync(
        Guid integrationConnectionId,
        string providerSourceId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeSource>> ListSourcesAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken);

    Task UpdateSourceAsync(KnowledgeSource source, CancellationToken cancellationToken);

    Task<KnowledgeSource?> ClaimNextSourceAsync(
        DateTime nowUtc,
        DateTime leaseExpiresAtUtc,
        CancellationToken cancellationToken);

    Task<bool> IsClaimCurrentAsync(
        Guid sourceId,
        Guid leaseId,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task<bool> CompleteClaimedSourceAsync(
        KnowledgeSource source,
        Guid leaseId,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeDocument>> ListDocumentsAsync(
        Guid workspaceId,
        Guid userId,
        bool includePrivateDocuments,
        string? category,
        int skip,
        int take,
        CancellationToken cancellationToken);

    Task<KnowledgeDocument?> GetDocumentByIdAsync(
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken);

    Task QueueReindexAsync(
        Guid workspaceId,
        Guid documentId,
        DateTime queuedAtUtc,
        CancellationToken cancellationToken);

    Task DeleteDocumentAsync(
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
        Guid workspaceId,
        Guid userId,
        bool includePrivateDocuments,
        string query,
        string? category,
        int limit,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null);

    Task<IReadOnlyList<KnowledgeSearchHit>> SearchSemanticAsync(
        Guid workspaceId,
        Guid userId,
        bool includePrivateDocuments,
        Vector queryEmbedding,
        string? category,
        int limit,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null);

    Task<KnowledgeIngestionJob?> ClaimNextJobAsync(
        DateTime nowUtc,
        DateTime leaseExpiresAtUtc,
        CancellationToken cancellationToken);

    Task<(long Ingestion, long Sources)> GetQueueDepthsAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task CompleteJobAsync(
        Guid jobId,
        IReadOnlyList<KnowledgeDocumentChunk> chunks,
        DateTime indexedAtUtc,
        CancellationToken cancellationToken);

    Task FailJobAsync(
        Guid jobId,
        string safeError,
        DateTime? retryAtUtc,
        int maximumAttempts,
        CancellationToken cancellationToken);
}

public sealed record KnowledgeSearchHit(
    Guid DocumentId,
    string DocumentName,
    int ChunkOrdinal,
    string Excerpt,
    string SourceType = "document",
    string SourceId = "",
    string? SourceUri = null);

public interface IDocumentTextExtractor
{
    string Extract(string contentType, Stream content);
}

public sealed class DocumentTextExtractionException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public interface ITextEmbeddingGenerator
{
    string ModelId { get; }
    int Dimensions { get; }

    Task<IReadOnlyList<Vector>> GenerateAsync(
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken);
}

