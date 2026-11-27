using Microsoft.EntityFrameworkCore;
using System.Data;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class EfKnowledgeRepository(ToolMeshDbContext dbContext) : IKnowledgeRepository
{
    public async Task<KnowledgeDocument?> GetCurrentSourceDocumentAsync(
        Guid sourceId,
        string sourceRecordId,
        CancellationToken cancellationToken) =>
        await dbContext.KnowledgeDocuments
            .AsNoTracking()
            .Where(document =>
                document.SourceId == sourceId &&
                document.SourceRecordId == sourceRecordId &&
                document.IsCurrent)
            .OrderByDescending(document => document.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddSourceAsync(KnowledgeSource source, CancellationToken cancellationToken)
    {
        dbContext.KnowledgeSources.Add(source);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<KnowledgeSource?> GetSourceByIdAsync(
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken) =>
        dbContext.KnowledgeSources.FirstOrDefaultAsync(
            source => source.WorkspaceId == workspaceId && source.Id == sourceId,
            cancellationToken);

    public Task<KnowledgeSource?> GetSourceByConnectionAsync(
        Guid integrationConnectionId,
        string providerSourceId,
        CancellationToken cancellationToken) =>
        dbContext.KnowledgeSources.FirstOrDefaultAsync(
            source =>
                source.IntegrationConnectionId == integrationConnectionId &&
                source.ProviderSourceId == providerSourceId,
            cancellationToken);

    public async Task<IReadOnlyList<KnowledgeSource>> ListSourcesAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken) =>
        await dbContext.KnowledgeSources
            .AsNoTracking()
            .Where(source =>
                source.WorkspaceId == workspaceId &&
                source.UserId == userId)
            .OrderByDescending(source => source.UpdatedAt)
            .ToListAsync(cancellationToken);

    public async Task UpdateSourceAsync(KnowledgeSource source, CancellationToken cancellationToken)
    {
        dbContext.KnowledgeSources.Update(source);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<KnowledgeSource?> ClaimNextSourceAsync(
        DateTime nowUtc,
        DateTime leaseExpiresAtUtc,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidateId = await dbContext.KnowledgeSources
                .Where(source =>
                    source.IsActive &&
                    source.NextSyncAtUtc <= nowUtc &&
                    (source.SyncLeaseExpiresAtUtc == null || source.SyncLeaseExpiresAtUtc <= nowUtc) &&
                    source.Status != KnowledgeSourceStatus.NeedsReauthorization &&
                    source.Status != KnowledgeSourceStatus.Revoked)
                .OrderBy(source => source.NextSyncAtUtc)
                .Select(source => source.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (candidateId == Guid.Empty)
            {
                return null;
            }

            var leaseId = Guid.NewGuid();
            var updated = await dbContext.KnowledgeSources
                .Where(source =>
                    source.Id == candidateId &&
                    source.IsActive &&
                    source.NextSyncAtUtc <= nowUtc &&
                    (source.SyncLeaseExpiresAtUtc == null || source.SyncLeaseExpiresAtUtc <= nowUtc))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(source => source.Status, KnowledgeSourceStatus.Syncing)
                        .SetProperty(source => source.SyncLeaseExpiresAtUtc, leaseExpiresAtUtc)
                        .SetProperty(source => source.SyncLeaseId, (Guid?)leaseId)
                        .SetProperty(source => source.UpdatedAt, nowUtc),
                    cancellationToken);
            if (updated > 0)
            {
                return await dbContext.KnowledgeSources
                    .AsNoTracking()
                    .FirstAsync(source => source.Id == candidateId, cancellationToken);
            }
        }

        return null;
    }

    public Task<bool> IsClaimCurrentAsync(
        Guid sourceId,
        Guid leaseId,
        DateTime nowUtc,
        CancellationToken cancellationToken) =>
        dbContext.KnowledgeSources.AnyAsync(
            source =>
                source.Id == sourceId &&
                source.IsActive &&
                source.SyncLeaseId == leaseId &&
                source.SyncLeaseExpiresAtUtc > nowUtc,
            cancellationToken);

    public async Task<bool> CompleteClaimedSourceAsync(
        KnowledgeSource source,
        Guid leaseId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var updated = await dbContext.KnowledgeSources
            .Where(item =>
                item.Id == source.Id &&
                item.WorkspaceId == source.WorkspaceId &&
                item.IsActive &&
                item.SyncLeaseId == leaseId &&
                item.SyncLeaseExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => item.Name, source.Name)
                    .SetProperty(item => item.SourceUri, source.SourceUri)
                    .SetProperty(item => item.Status, source.Status)
                    .SetProperty(item => item.IsActive, source.IsActive)
                    .SetProperty(item => item.LastSyncedAtUtc, source.LastSyncedAtUtc)
                    .SetProperty(item => item.ProviderModifiedAtUtc, source.ProviderModifiedAtUtc)
                    .SetProperty(item => item.NextSyncAtUtc, source.NextSyncAtUtc)
                    .SetProperty(item => item.SyncLeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(item => item.SyncLeaseId, (Guid?)null)
                    .SetProperty(item => item.SyncFailureCount, source.SyncFailureCount)
                    .SetProperty(item => item.LastError, source.LastError)
                    .SetProperty(item => item.UpdatedAt, source.UpdatedAt),
                cancellationToken);
        return updated > 0;
    }

    public async Task AddDocumentAsync(
        KnowledgeDocument document,
        KnowledgeIngestionJob ingestionJob,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var latestVersion = await dbContext.KnowledgeDocuments
            .Where(item => item.WorkspaceId == document.WorkspaceId && item.Name == document.Name)
            .MaxAsync(item => (int?)item.VersionNumber, cancellationToken) ?? 0;
        document.VersionNumber = latestVersion + 1;
        document.IsCurrent = latestVersion == 0;
        dbContext.KnowledgeDocuments.Add(document);
        dbContext.KnowledgeIngestionJobs.Add(ingestionJob);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<KnowledgeDocument>> ListDocumentsAsync(
        Guid workspaceId,
        Guid userId,
        bool includePrivateDocuments,
        string? category,
        int skip,
        int take,
        CancellationToken cancellationToken) =>
        await dbContext.KnowledgeDocuments
            .AsNoTracking()
            .Where(document =>
                document.WorkspaceId == workspaceId &&
                (document.SourceId != null
                    ? dbContext.KnowledgeSources.Any(source =>
                        source.Id == document.SourceId &&
                        source.IsActive &&
                        source.UserId == userId &&
                        (source.ProviderModifiedAtUtc == null ||
                         source.ProviderModifiedAtUtc == document.ProviderModifiedAtUtc))
                    : (!document.IsPrivate || includePrivateDocuments || document.UploadedByUserId == userId)) &&
                (category == null || document.Category == category))
            .OrderByDescending(document => document.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<KnowledgeDocument?> GetDocumentByIdAsync(
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken) =>
        dbContext.KnowledgeDocuments
            .AsNoTracking()
            .Include(document => document.Source)
            .FirstOrDefaultAsync(
                document => document.Id == documentId && document.WorkspaceId == workspaceId,
                cancellationToken);

    public async Task QueueReindexAsync(
        Guid workspaceId,
        Guid documentId,
        DateTime queuedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var document = await dbContext.KnowledgeDocuments
            .FirstOrDefaultAsync(
                item => item.Id == documentId && item.WorkspaceId == workspaceId,
                cancellationToken)
            ?? throw new KeyNotFoundException("The document was not found in this workspace.");
        var job = await dbContext.KnowledgeIngestionJobs
            .FirstOrDefaultAsync(
                item => item.DocumentId == documentId && item.WorkspaceId == workspaceId,
                cancellationToken)
            ?? throw new InvalidOperationException("The document has no ingestion job.");

        document.Status = KnowledgeDocumentStatus.Pending;
        document.ProcessingError = null;
        document.UpdatedAt = queuedAtUtc;
        job.Status = KnowledgeIngestionJobStatus.Pending;
        job.AttemptCount = 0;
        job.AvailableAtUtc = queuedAtUtc;
        job.LeaseExpiresAtUtc = null;
        job.LastError = null;
        job.UpdatedAt = queuedAtUtc;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteDocumentAsync(
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var document = await dbContext.KnowledgeDocuments
            .FirstOrDefaultAsync(
                item => item.Id == documentId && item.WorkspaceId == workspaceId,
                cancellationToken);
        if (document is null)
        {
            return;
        }

        var wasCurrent = document.IsCurrent;
        var name = document.Name;
        if (wasCurrent)
        {
            await dbContext.KnowledgeDocuments
                .Where(item => item.Id == documentId && item.WorkspaceId == workspaceId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.IsCurrent, false),
                    cancellationToken);
            document.IsCurrent = false;
        }

        dbContext.KnowledgeDocuments.Remove(document);
        if (wasCurrent)
        {
            var replacement = await dbContext.KnowledgeDocuments
                .Where(item =>
                    item.WorkspaceId == workspaceId &&
                    item.Name == name &&
                    item.Id != documentId &&
                    item.Status == KnowledgeDocumentStatus.Indexed)
                .OrderByDescending(item => item.VersionNumber)
                .FirstOrDefaultAsync(cancellationToken);
            if (replacement is not null)
            {
                replacement.IsCurrent = true;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
        Guid workspaceId,
        Guid userId,
        bool includePrivateDocuments,
        string query,
        string? category,
        int limit,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null)
    {
        var pattern = $"%{EscapeLikePattern(query)}%";
        var results = await (
                from chunk in dbContext.KnowledgeDocumentChunks.AsNoTracking()
                join document in dbContext.KnowledgeDocuments.AsNoTracking()
                    on chunk.DocumentId equals document.Id
                where chunk.WorkspaceId == workspaceId &&
                      document.WorkspaceId == workspaceId &&
                      document.Status == KnowledgeDocumentStatus.Indexed &&
                      document.IsCurrent &&
                      (sourceIds == null ||
                       document.SourceId != null && sourceIds.Contains(document.SourceId.Value)) &&
                      (document.SourceId != null
                          ? dbContext.KnowledgeSources.Any(source =>
                              source.Id == document.SourceId &&
                              source.IsActive &&
                              source.UserId == userId &&
                              (source.ProviderModifiedAtUtc == null ||
                               source.ProviderModifiedAtUtc == document.ProviderModifiedAtUtc))
                          : (!document.IsPrivate || includePrivateDocuments || document.UploadedByUserId == userId)) &&
                      (category == null || document.Category == category) &&
                      EF.Functions.ILike(chunk.Content, pattern, "\\")
                orderby document.CreatedAt descending, chunk.Ordinal
                select new
                {
                    document.Id,
                    document.Name,
                    chunk.Ordinal,
                    chunk.Content,
                    SourceProvider = document.Source == null ? null : document.Source.Provider,
                    document.SourceRecordId,
                    document.SourceUri,
                })
            .Take(limit)
            .ToListAsync(cancellationToken);

        return results.Select(result => new KnowledgeSearchHit(
                result.Id,
                result.Name,
                result.Ordinal,
                result.Content,
                result.SourceProvider ?? "document",
                result.SourceRecordId ?? result.Id.ToString("D"),
                result.SourceUri))
            .ToList();
    }

    public async Task<IReadOnlyList<KnowledgeSearchHit>> SearchSemanticAsync(
        Guid workspaceId,
        Guid userId,
        bool includePrivateDocuments,
        Vector queryEmbedding,
        string? category,
        int limit,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null)
    {
        var results = await (
                from chunk in dbContext.KnowledgeDocumentChunks.AsNoTracking()
                join document in dbContext.KnowledgeDocuments.AsNoTracking()
                    on chunk.DocumentId equals document.Id
                where chunk.WorkspaceId == workspaceId &&
                      document.WorkspaceId == workspaceId &&
                      document.Status == KnowledgeDocumentStatus.Indexed &&
                      document.IsCurrent &&
                      (sourceIds == null ||
                       document.SourceId != null && sourceIds.Contains(document.SourceId.Value)) &&
                      (document.SourceId != null
                          ? dbContext.KnowledgeSources.Any(source =>
                              source.Id == document.SourceId &&
                              source.IsActive &&
                              source.UserId == userId &&
                              (source.ProviderModifiedAtUtc == null ||
                               source.ProviderModifiedAtUtc == document.ProviderModifiedAtUtc))
                          : (!document.IsPrivate || includePrivateDocuments || document.UploadedByUserId == userId)) &&
                      (category == null || document.Category == category) &&
                      chunk.Embedding != null
                orderby chunk.Embedding!.CosineDistance(queryEmbedding)
                select new
                {
                    document.Id,
                    document.Name,
                    chunk.Ordinal,
                    chunk.Content,
                    SourceProvider = document.Source == null ? null : document.Source.Provider,
                    document.SourceRecordId,
                    document.SourceUri,
                })
            .Take(limit)
            .ToListAsync(cancellationToken);

        return results.Select(result => new KnowledgeSearchHit(
                result.Id,
                result.Name,
                result.Ordinal,
                result.Content,
                result.SourceProvider ?? "document",
                result.SourceRecordId ?? result.Id.ToString("D"),
                result.SourceUri))
            .ToList();
    }

    public async Task<KnowledgeIngestionJob?> ClaimNextJobAsync(
        DateTime nowUtc,
        DateTime leaseExpiresAtUtc,
        CancellationToken cancellationToken)
    {
        const int maximumAttempts = 5;
        var exhausted = await dbContext.KnowledgeIngestionJobs
            .AsNoTracking()
            .Where(job =>
                job.Status == KnowledgeIngestionJobStatus.Processing &&
                job.AttemptCount >= maximumAttempts &&
                job.LeaseExpiresAtUtc <= nowUtc)
            .Select(job => new { job.Id, job.DocumentId, job.WorkspaceId })
            .ToListAsync(cancellationToken);
        foreach (var item in exhausted)
        {
            await FailJobAsync(
                item.Id,
                "The document could not be processed after repeated attempts.",
                null,
                maximumAttempts,
                cancellationToken);
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidateId = await dbContext.KnowledgeIngestionJobs
                .Where(job =>
                    job.AttemptCount < maximumAttempts &&
                    ((job.Status == KnowledgeIngestionJobStatus.Pending && job.AvailableAtUtc <= nowUtc) ||
                     (job.Status == KnowledgeIngestionJobStatus.Processing && job.LeaseExpiresAtUtc <= nowUtc)))
                .OrderBy(job => job.AvailableAtUtc)
                .Select(job => job.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (candidateId == Guid.Empty)
            {
                return null;
            }

            var updated = await dbContext.KnowledgeIngestionJobs
                .Where(job =>
                    job.Id == candidateId &&
                    job.AttemptCount < maximumAttempts &&
                    ((job.Status == KnowledgeIngestionJobStatus.Pending && job.AvailableAtUtc <= nowUtc) ||
                     (job.Status == KnowledgeIngestionJobStatus.Processing && job.LeaseExpiresAtUtc <= nowUtc)))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(job => job.Status, KnowledgeIngestionJobStatus.Processing)
                        .SetProperty(job => job.AttemptCount, job => job.AttemptCount + 1)
                        .SetProperty(job => job.LeaseExpiresAtUtc, leaseExpiresAtUtc)
                        .SetProperty(job => job.UpdatedAt, nowUtc),
                    cancellationToken);
            if (updated == 0)
            {
                continue;
            }

            var claimed = await dbContext.KnowledgeIngestionJobs
                .AsNoTracking()
                .FirstAsync(job => job.Id == candidateId, cancellationToken);
            await dbContext.KnowledgeDocuments
                .Where(document => document.Id == claimed.DocumentId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(document => document.Status, KnowledgeDocumentStatus.Processing)
                        .SetProperty(document => document.UpdatedAt, nowUtc),
                    cancellationToken);
            return claimed;
        }

        return null;
    }

    public async Task<(long Ingestion, long Sources)> GetQueueDepthsAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var ingestion = await dbContext.KnowledgeIngestionJobs
            .LongCountAsync(job =>
                (job.Status == KnowledgeIngestionJobStatus.Pending && job.AvailableAtUtc <= nowUtc) ||
                (job.Status == KnowledgeIngestionJobStatus.Processing && job.LeaseExpiresAtUtc <= nowUtc),
                cancellationToken);
        var sources = await dbContext.KnowledgeSources
            .LongCountAsync(source =>
                source.IsActive &&
                source.NextSyncAtUtc <= nowUtc &&
                (source.SyncLeaseExpiresAtUtc == null || source.SyncLeaseExpiresAtUtc <= nowUtc) &&
                source.Status != KnowledgeSourceStatus.NeedsReauthorization &&
                source.Status != KnowledgeSourceStatus.Revoked,
                cancellationToken);
        return (ingestion, sources);
    }

    public async Task CompleteJobAsync(
        Guid jobId,
        IReadOnlyList<KnowledgeDocumentChunk> chunks,
        DateTime indexedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var job = await dbContext.KnowledgeIngestionJobs
            .FirstOrDefaultAsync(
                item => item.Id == jobId && item.Status == KnowledgeIngestionJobStatus.Processing,
                cancellationToken)
            ?? throw new InvalidOperationException("The ingestion job is not currently claimed.");

        var document = await dbContext.KnowledgeDocuments
            .FirstAsync(item => item.Id == job.DocumentId && item.WorkspaceId == job.WorkspaceId, cancellationToken);
        var oldChunks = dbContext.KnowledgeDocumentChunks.Where(chunk => chunk.DocumentId == document.Id);
        await oldChunks.ExecuteDeleteAsync(cancellationToken);
        dbContext.KnowledgeDocumentChunks.AddRange(chunks);
        document.Status = KnowledgeDocumentStatus.Indexed;
        await dbContext.KnowledgeDocuments
            .Where(item =>
                item.WorkspaceId == document.WorkspaceId &&
                item.Name == document.Name &&
                item.Id != document.Id &&
                item.IsCurrent)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.IsCurrent, false),
                cancellationToken);
        document.IsCurrent = true;
        document.ProcessingError = null;
        document.IndexedAt = indexedAtUtc;
        document.UpdatedAt = indexedAtUtc;
        job.Status = KnowledgeIngestionJobStatus.Completed;
        job.LeaseExpiresAtUtc = null;
        job.LastError = null;
        job.UpdatedAt = indexedAtUtc;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task FailJobAsync(
        Guid jobId,
        string safeError,
        DateTime? retryAtUtc,
        int maximumAttempts,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var job = await dbContext.KnowledgeIngestionJobs
            .FirstOrDefaultAsync(job => job.Id == jobId, cancellationToken)
            ?? throw new InvalidOperationException("The ingestion job does not exist.");
        var now = DateTime.UtcNow;
        var retry = retryAtUtc.HasValue && job.AttemptCount < maximumAttempts;
        job.Status = retry ? KnowledgeIngestionJobStatus.Pending : KnowledgeIngestionJobStatus.Failed;
        job.AvailableAtUtc = retry ? retryAtUtc!.Value : now;
        job.LeaseExpiresAtUtc = null;
        job.LastError = safeError;
        job.UpdatedAt = now;

        var document = await dbContext.KnowledgeDocuments
            .FirstAsync(item => item.Id == job.DocumentId && item.WorkspaceId == job.WorkspaceId, cancellationToken);
        document.Status = retry ? KnowledgeDocumentStatus.Pending : KnowledgeDocumentStatus.Failed;
        document.ProcessingError = safeError;
        document.UpdatedAt = now;
        if (!retry && document.IsCurrent)
        {
            await dbContext.KnowledgeDocuments
                .Where(item => item.Id == document.Id && item.WorkspaceId == document.WorkspaceId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.IsCurrent, false),
                    cancellationToken);
            document.IsCurrent = false;
            var replacement = await dbContext.KnowledgeDocuments
                .Where(item =>
                    item.WorkspaceId == document.WorkspaceId &&
                    item.Name == document.Name &&
                    item.Id != document.Id &&
                    item.Status == KnowledgeDocumentStatus.Indexed)
                .OrderByDescending(item => item.VersionNumber)
                .FirstOrDefaultAsync(cancellationToken);
            if (replacement is not null)
            {
                replacement.IsCurrent = true;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static string EscapeLikePattern(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
