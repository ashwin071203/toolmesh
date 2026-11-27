using System.Security.Cryptography;
using System.Text;
using System.IO.Compression;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed class KnowledgeService(
    IWorkspaceRepository workspaceRepository,
    IKnowledgeRepository knowledgeRepository,
    IObjectStorage objectStorage,
    ITextEmbeddingGenerator embeddingGenerator,
    IKnowledgeReranker reranker,
    KnowledgeRetrievalOptions retrievalOptions) : IKnowledgeService, IKnowledgeSourceDocumentService
{
    public const int MaximumDocumentSizeBytes = 10 * 1024 * 1024;
    private static readonly string[] SupportedCategories =
        ["General", "Policies", "Runbooks", "Technical", "Reference"];
    private const int MaximumPageSize = 100;
    private const int MaximumSearchResults = 50;

    public async Task<KnowledgeDocumentDto> UploadAsync(
        Guid userId,
        Guid workspaceId,
        string fileName,
        string contentType,
        string category,
        bool isPrivate,
        Stream content,
        CancellationToken cancellationToken)
    {
        return await UploadCoreAsync(
            userId,
            workspaceId,
            fileName,
            contentType,
            category,
            isPrivate,
            content,
            allowWrite: true,
            sourceId: null,
            sourceRecordId: null,
            sourceUri: null,
            providerModifiedAtUtc: null,
            cancellationToken);
    }

    public async Task<KnowledgeDocumentDto> UploadSourceDocumentAsync(
        Guid userId,
        Guid workspaceId,
        Guid sourceId,
        string sourceRecordId,
        string sourceUri,
        DateTime? providerModifiedAtUtc,
        string fileName,
        Stream content,
        CancellationToken cancellationToken)
    {
        if (sourceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(sourceRecordId) ||
            sourceRecordId.Length > 256 ||
            !Uri.TryCreate(sourceUri, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new KnowledgeValidationException("The connected source metadata is invalid.");
        }

        return await UploadCoreAsync(
            userId,
            workspaceId,
            fileName,
            "text/plain",
            "Reference",
            isPrivate: true,
            content,
            allowWrite: false,
            sourceId,
            sourceRecordId,
            uri.AbsoluteUri,
            providerModifiedAtUtc,
            cancellationToken);
    }

    private async Task<KnowledgeDocumentDto> UploadCoreAsync(
        Guid userId,
        Guid workspaceId,
        string fileName,
        string contentType,
        string category,
        bool isPrivate,
        Stream content,
        bool allowWrite,
        Guid? sourceId,
        string? sourceRecordId,
        string? sourceUri,
        DateTime? providerModifiedAtUtc,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAccessAsync(userId, workspaceId, allowWrite, cancellationToken);

        var safeName = ValidateFileMetadata(fileName, contentType);
        contentType = contentType.ToLowerInvariant();
        var normalizedCategory = NormalizeCategory(category);
        var bytes = await ReadBoundedAsync(content, cancellationToken);
        if (bytes.Length == 0)
        {
            throw new KnowledgeValidationException("The document is empty.");
        }

        if (contentType is "text/plain" or "text/markdown")
        {
            try
            {
                var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                    .GetString(bytes);
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new KnowledgeValidationException("The document is empty.");
                }
            }
            catch (DecoderFallbackException)
            {
                throw new KnowledgeValidationException("Only valid UTF-8 text files can be indexed.");
            }
        }
        else
        {
            ValidateBinaryDocument(contentType, bytes);
        }

        var now = DateTime.UtcNow;
        var documentId = Guid.NewGuid();
        var objectKey = $"workspaces/{workspaceId:D}/documents/{documentId:D}";
        var document = new KnowledgeDocument
        {
            Id = documentId,
            WorkspaceId = workspaceId,
            UploadedByUserId = userId,
            Name = safeName,
            Category = normalizedCategory,
            IsPrivate = isPrivate,
            ContentType = contentType,
            SizeBytes = bytes.LongLength,
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
            ObjectKey = objectKey,
            SourceId = sourceId,
            SourceRecordId = sourceRecordId,
            SourceUri = sourceUri,
            ProviderModifiedAtUtc = providerModifiedAtUtc,
            Status = KnowledgeDocumentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var job = new KnowledgeIngestionJob
        {
            WorkspaceId = workspaceId,
            DocumentId = documentId,
            Status = KnowledgeIngestionJobStatus.Pending,
            AvailableAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await using (var stream = new MemoryStream(bytes, writable: false))
        {
            await objectStorage.StoreAsync(
                objectKey,
                stream,
                bytes.LongLength,
                contentType,
                cancellationToken);
        }

        try
        {
            await knowledgeRepository.AddDocumentAsync(document, job, cancellationToken);
        }
        catch (Exception persistenceException)
        {
            try
            {
                await objectStorage.DeleteAsync(objectKey, CancellationToken.None);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "The document record could not be saved and its stored object could not be removed.",
                    persistenceException,
                    cleanupException);
            }

            throw;
        }

        return document.ToDto();
    }

    public async Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        string? category,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var membership = await EnsureWorkspaceAccessAsync(userId, workspaceId, allowWrite: false, cancellationToken);
        var normalizedCategory = category is null ? null : NormalizeCategory(category);
        if (page < 1 || pageSize is < 1 or > MaximumPageSize)
        {
            throw new KnowledgeValidationException($"Page must be positive and page size must be between 1 and {MaximumPageSize}.");
        }

        var skip = checked((page - 1) * pageSize);
        if (skip > 100_000)
        {
            throw new KnowledgeValidationException("The requested page is too large.");
        }

        var documents = await knowledgeRepository.ListDocumentsAsync(
            workspaceId,
            userId,
            CanManagePrivateDocuments(membership.Role),
            normalizedCategory,
            skip,
            pageSize,
            cancellationToken);
        return documents.Select(document => document.ToDto()).ToList();
    }

    public async Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
        Guid userId,
        Guid workspaceId,
        string query,
        string? category,
        int limit,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null)
    {
        var membership = await EnsureWorkspaceAccessAsync(userId, workspaceId, allowWrite: false, cancellationToken);
        var normalizedQuery = query.Trim();
        var normalizedCategory = category is null ? null : NormalizeCategory(category);
        if (normalizedQuery.Length is < 2 or > 200)
        {
            throw new KnowledgeValidationException("Search query must be between 2 and 200 characters.");
        }

        if (limit is < 1 or > MaximumSearchResults)
        {
            throw new KnowledgeValidationException($"Search limit must be between 1 and {MaximumSearchResults}.");
        }

        var embeddings = await embeddingGenerator.GenerateAsync([normalizedQuery], cancellationToken);
        if (embeddings.Count != 1 || embeddings[0].Memory.Length != embeddingGenerator.Dimensions)
        {
            throw new IOException("The embedding service returned an invalid query vector.");
        }

        var options = retrievalOptions;
        var candidateLimit = (int)Math.Min(
            MaximumSearchResults,
            (long)limit * options.CandidateMultiplier);
        var keywordResults = await knowledgeRepository.SearchAsync(
            workspaceId,
            userId,
            CanManagePrivateDocuments(membership.Role),
            normalizedQuery,
            normalizedCategory,
            candidateLimit,
            cancellationToken,
            sourceIds);
        var semanticResults = await knowledgeRepository.SearchSemanticAsync(
            workspaceId,
            userId,
            CanManagePrivateDocuments(membership.Role),
            embeddings[0],
            normalizedCategory,
            candidateLimit,
            cancellationToken,
            sourceIds);
        var fusedResults = RankHybridResults(
            keywordResults,
            semanticResults,
            options.EnableReranking ? candidateLimit : limit,
            options);
        return options.EnableReranking
            ? await reranker.RerankAsync(normalizedQuery, fusedResults, limit, cancellationToken)
            : fusedResults;
    }

    public async Task ReindexAsync(
        Guid userId,
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var membership = await EnsureWorkspaceAccessAsync(userId, workspaceId, allowWrite: true, cancellationToken);
        var document = await GetAuthorizedDocumentAsync(
            userId,
            workspaceId,
            documentId,
            membership,
            cancellationToken);
        await knowledgeRepository.QueueReindexAsync(
            workspaceId,
            document.Id,
            DateTime.UtcNow,
            cancellationToken);
    }

    public async Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        var membership = await EnsureWorkspaceAccessAsync(userId, workspaceId, allowWrite: true, cancellationToken);
        var document = await GetAuthorizedDocumentAsync(
            userId,
            workspaceId,
            documentId,
            membership,
            cancellationToken);
        await objectStorage.DeleteAsync(document.ObjectKey, cancellationToken);
        await knowledgeRepository.DeleteDocumentAsync(workspaceId, documentId, cancellationToken);
    }

    private async Task<KnowledgeDocument> GetAuthorizedDocumentAsync(
        Guid userId,
        Guid workspaceId,
        Guid documentId,
        WorkspaceMember membership,
        CancellationToken cancellationToken)
    {
        var document = await knowledgeRepository.GetDocumentByIdAsync(
            workspaceId,
            documentId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The document was not found in this workspace.");
        if (document.SourceId is not null &&
            (document.Source is null || !document.Source.IsActive || document.Source.UserId != userId))
        {
            throw new UnauthorizedAccessException("The user cannot manage this connected-source document.");
        }

        if (document.IsPrivate &&
            document.UploadedByUserId != userId &&
            !CanManagePrivateDocuments(membership.Role))
        {
            throw new UnauthorizedAccessException("The user cannot manage this private document.");
        }

        return document;
    }

    private async Task<WorkspaceMember> EnsureWorkspaceAccessAsync(
        Guid userId,
        Guid workspaceId,
        bool allowWrite,
        CancellationToken cancellationToken)
    {
        var membership = await workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken);
        if (membership is null)
        {
            throw new UnauthorizedAccessException("The user is not a member of this workspace.");
        }

        if (allowWrite && membership.Role is WorkspaceRole.Viewer or WorkspaceRole.Auditor)
        {
            throw new UnauthorizedAccessException("The user's workspace role cannot upload documents.");
        }

        return membership;
    }

    private static bool CanManagePrivateDocuments(WorkspaceRole role) =>
        role is WorkspaceRole.Owner or WorkspaceRole.Administrator;

    private static string NormalizeCategory(string? category)
    {
        var normalized = (category ?? string.Empty).Trim();
        var match = SupportedCategories.FirstOrDefault(
            supported => string.Equals(supported, normalized, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new KnowledgeValidationException(
            $"Category must be one of: {string.Join(", ", SupportedCategories)}.");
    }

    private static string ValidateFileMetadata(string fileName, string contentType)
    {
        var normalizedName = fileName.Replace('\\', '/');
        var safeName = normalizedName[(normalizedName.LastIndexOf('/') + 1)..].Trim();
        if (safeName.Length is 0 or > 200 || safeName.Any(char.IsControl))
        {
            throw new KnowledgeValidationException("The document filename is invalid.");
        }

        var extension = Path.GetExtension(safeName);
        var expectedContentType = extension.ToLowerInvariant() switch
        {
            ".txt" => "text/plain",
            ".md" => "text/markdown",
            ".pdf" => "application/pdf",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => throw new KnowledgeValidationException("Only .txt, .md, .pdf, and .docx documents are currently supported."),
        };
        if (!string.Equals(contentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new KnowledgeValidationException("The document content type does not match its file extension.");
        }

        return safeName;
    }

    private static void ValidateBinaryDocument(string contentType, byte[] bytes)
    {
        if (contentType == "application/pdf")
        {
            var headerLength = Math.Min(bytes.Length, 1024);
            if (bytes.AsSpan(0, headerLength).IndexOf("%PDF-"u8) < 0)
            {
                throw new KnowledgeValidationException("The file does not have a valid PDF signature.");
            }

            return;
        }

        try
        {
            using var archive = new ZipArchive(
                new MemoryStream(bytes, writable: false),
                ZipArchiveMode.Read,
                leaveOpen: false);
            if (archive.Entries.Count > 10_000)
            {
                throw new KnowledgeValidationException("The file is not a valid, bounded DOCX document.");
            }

            const long maximumExpandedSize = 100L * 1024 * 1024;
            long expandedSize = 0;
            foreach (var entry in archive.Entries)
            {
                if (entry.Length > maximumExpandedSize - expandedSize)
                {
                    throw new KnowledgeValidationException("The expanded DOCX content exceeds the size limit.");
                }

                expandedSize += entry.Length;
            }

            if (archive.GetEntry("[Content_Types].xml") is null ||
                archive.GetEntry("word/document.xml") is null)
            {
                throw new KnowledgeValidationException("The file is not a valid, bounded DOCX document.");
            }
        }
        catch (InvalidDataException)
        {
            throw new KnowledgeValidationException("The file does not contain a valid DOCX archive.");
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream content, CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        var readBuffer = new byte[64 * 1024];
        while (true)
        {
            var read = await content.ReadAsync(readBuffer, cancellationToken);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > MaximumDocumentSizeBytes)
            {
                throw new KnowledgeValidationException(
                    $"Documents cannot exceed {MaximumDocumentSizeBytes} bytes.");
            }

            await buffer.WriteAsync(readBuffer.AsMemory(0, read), cancellationToken);
        }
    }

    private static IReadOnlyList<KnowledgeSearchHit> RankHybridResults(
        IReadOnlyList<KnowledgeSearchHit> keywordResults,
        IReadOnlyList<KnowledgeSearchHit> semanticResults,
        int limit,
        KnowledgeRetrievalOptions options)
    {
        var ranked = new Dictionary<(Guid DocumentId, int ChunkOrdinal), (KnowledgeSearchHit Hit, double Score)>();
        AddRankedResults(keywordResults, options.KeywordWeight);
        AddRankedResults(semanticResults, options.SemanticWeight);
        return ranked.Values
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Hit.DocumentName, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(item => item.Hit)
            .ToList();

        void AddRankedResults(IReadOnlyList<KnowledgeSearchHit> results, double weight)
        {
            for (var index = 0; index < results.Count; index++)
            {
                var hit = results[index];
                var key = (hit.DocumentId, hit.ChunkOrdinal);
                var score = weight / (options.ReciprocalRankConstant + index + 1);
                if (ranked.TryGetValue(key, out var existing))
                {
                    ranked[key] = (existing.Hit, existing.Score + score);
                }
                else
                {
                    ranked.Add(key, (hit, score));
                }
            }
        }
    }

}

public sealed class KnowledgeValidationException(string message) : Exception(message);
