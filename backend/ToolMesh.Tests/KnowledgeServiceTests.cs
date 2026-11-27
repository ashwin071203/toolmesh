using System.Text;
using System.Text.Json;
using Xunit.Abstractions;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using Pgvector;

namespace ToolMesh.Tests;

public sealed class KnowledgeServiceTests
{
    private readonly ITestOutputHelper output;

    public KnowledgeServiceTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public async Task UploadAsync_stores_private_object_and_creates_tenant_scoped_job()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var repository = new StubKnowledgeRepository();
        var storage = new StubObjectStorage();
        var service = new KnowledgeService(
            new StubWorkspaceRepository(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Member,
            }),
            repository,
            storage,
            new StubEmbeddingGenerator(),
            new StubKnowledgeReranker(),
            new KnowledgeRetrievalOptions());

        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("# requirements\nKeep this private."));
        var result = await service.UploadAsync(
            userId,
            workspaceId,
            @"uploads\requirements.md",
            "text/markdown",
            "General",
            false,
            content,
            CancellationToken.None);

        Assert.Equal("requirements.md", result.Name);
        Assert.Equal("Pending", result.Status);
        Assert.Equal(workspaceId, result.WorkspaceId);
        Assert.NotNull(repository.Document);
        Assert.NotNull(repository.Job);
        Assert.Equal(repository.Document!.Id, repository.Job!.DocumentId);
        Assert.StartsWith($"workspaces/{workspaceId:D}/documents/", repository.Document.ObjectKey, StringComparison.Ordinal);
        Assert.Contains(repository.Document.ObjectKey, storage.Objects.Keys);
        Assert.DoesNotContain("objectKey", JsonSerializer.Serialize(result), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UploadAsync_removes_stored_object_when_document_and_job_persistence_fails()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var repository = new StubKnowledgeRepository
        {
            AddDocumentFailure = new InvalidOperationException("Database write failed."),
        };
        var storage = new StubObjectStorage();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            storage);
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("Persist this safely."));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UploadAsync(
                userId,
                workspaceId,
                "requirements.txt",
                "text/plain",
                "General",
                false,
                content,
                CancellationToken.None));

        Assert.Equal("Database write failed.", exception.Message);
        Assert.Empty(storage.Objects);
    }

    [Theory]
    [InlineData("notes.pdf", "text/plain")]
    [InlineData("notes.txt", "application/octet-stream")]
    [InlineData("../", "text/plain")]
    public async Task UploadAsync_rejects_unsupported_or_mismatched_metadata(string name, string contentType)
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var storage = new StubObjectStorage();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            new StubKnowledgeRepository(),
            storage);
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("text"));

        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.UploadAsync(userId, workspaceId, name, contentType, "General", false, content, CancellationToken.None));

        Assert.Empty(storage.Objects);
    }

    [Theory]
    [InlineData("brief.txt", "text/plain")]
    [InlineData("brief.md", "text/markdown")]
    public async Task UploadAsync_accepts_supported_text_formats(string name, string contentType)
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var repository = new StubKnowledgeRepository();
        var storage = new StubObjectStorage();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            storage);
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("Valid document content"));

        var result = await service.UploadAsync(
            userId,
            workspaceId,
            name,
            contentType,
            "General",
            false,
            content,
            CancellationToken.None);

        Assert.Equal("Pending", result.Status);
        Assert.Equal(contentType, repository.Document?.ContentType);
        Assert.Contains(repository.Document!.ObjectKey, storage.Objects.Keys);
    }

    [Fact]
    public async Task UploadSourceDocumentAsync_keeps_provider_metadata_and_private_access()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var modifiedAt = DateTime.UtcNow;
        var repository = new StubKnowledgeRepository();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage());
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("Notion source text"));

        var result = await ((IKnowledgeSourceDocumentService)service).UploadSourceDocumentAsync(
            userId,
            workspaceId,
            sourceId,
            "page-123",
            "https://www.notion.so/example",
            modifiedAt,
            "notion-source.txt",
            content,
            CancellationToken.None);

        Assert.True(repository.Document!.IsPrivate);
        Assert.Equal(sourceId, repository.Document.SourceId);
        Assert.Equal("page-123", repository.Document.SourceRecordId);
        Assert.Equal("https://www.notion.so/example", result.SourceUri);
        Assert.Equal(modifiedAt, repository.Document.ProviderModifiedAtUtc);
    }

    [Theory]
    [InlineData("brief.pdf", "application/pdf")]
    [InlineData("brief.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public async Task UploadAsync_rejects_binary_files_with_mismatched_signatures(string name, string contentType)
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var storage = new StubObjectStorage();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            new StubKnowledgeRepository(),
            storage);
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("not a binary document"));

        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.UploadAsync(userId, workspaceId, name, contentType, "General", false, content, CancellationToken.None));

        Assert.Empty(storage.Objects);
    }

    [Fact]
    public async Task UploadAsync_rejects_oversize_and_invalid_utf8_files()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var storage = new StubObjectStorage();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            new StubKnowledgeRepository(),
            storage);
        await using var oversized = new MemoryStream(new byte[KnowledgeService.MaximumDocumentSizeBytes + 1]);
        await using var invalidUtf8 = new MemoryStream([0xff, 0xfe, 0xfd]);
        await using var whitespace = new MemoryStream(Encoding.UTF8.GetBytes(" \r\n\t"));

        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.UploadAsync(userId, workspaceId, "large.txt", "text/plain", "General", false, oversized, CancellationToken.None));
        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.UploadAsync(userId, workspaceId, "invalid.txt", "text/plain", "General", false, invalidUtf8, CancellationToken.None));
        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.UploadAsync(userId, workspaceId, "blank.txt", "text/plain", "General", false, whitespace, CancellationToken.None));

        Assert.Empty(storage.Objects);
    }

    [Fact]
    public async Task Workspace_membership_is_required_before_upload_or_search()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var repository = new StubKnowledgeRepository();
        var storage = new StubObjectStorage();
        var service = new KnowledgeService(
            new StubWorkspaceRepository(null),
            repository,
            storage,
            new StubEmbeddingGenerator(),
            new StubKnowledgeReranker(),
            new KnowledgeRetrievalOptions());
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes("private"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.UploadAsync(userId, workspaceId, "private.txt", "text/plain", "General", false, content, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.SearchAsync(userId, workspaceId, "private", null, 10, CancellationToken.None));

        Assert.Empty(storage.Objects);
        Assert.Equal(Guid.Empty, repository.LastSearchWorkspaceId);
    }

    [Fact]
    public async Task SearchAsync_merges_keyword_and_vector_ranks_with_workspace_acl()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var firstKeyword = new KnowledgeSearchHit(Guid.NewGuid(), "Alpha", 0, "Keyword match");
        var shared = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Shared",
            1,
            "Both retrieval methods",
            "Notion",
            "page-123",
            "https://www.notion.so/example");
        var semanticOnly = new KnowledgeSearchHit(Guid.NewGuid(), "Zeta", 2, "Vector match");
        var repository = new StubKnowledgeRepository
        {
            KeywordResults = [firstKeyword, shared],
            SemanticResults = [shared, semanticOnly],
        };
        var reranker = new StubKnowledgeReranker();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage(),
            reranker: reranker);

        var results = await service.SearchAsync(
            userId,
            workspaceId,
            "access policy",
            "Policies",
            3,
            CancellationToken.None);

        Assert.Equal(shared, results[0]);
        Assert.Equal(workspaceId, repository.LastSearchWorkspaceId);
        Assert.False(repository.LastIncludePrivateDocuments);
        Assert.Equal("Policies", repository.LastSearchCategory);
        Assert.Equal("Notion", results[0].SourceType);
        Assert.Equal("page-123", results[0].SourceId);
        Assert.Equal("https://www.notion.so/example", results[0].SourceUri);
        Assert.False(reranker.WasCalled);
    }

    [Fact]
    public async Task SearchAsync_uses_the_configured_embedding_dimension()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var repository = new StubKnowledgeRepository();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage(),
            embeddingDimensions: 512);

        await service.SearchAsync(
            userId,
            workspaceId,
            "access policy",
            null,
            5,
            CancellationToken.None);

        Assert.Equal(512, repository.LastSemanticEmbeddingDimensions);
    }

    [Fact]
    public async Task SearchAsync_applies_source_allowlist_to_both_hybrid_retrievers()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var sourceIds = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var repository = new StubKnowledgeRepository();
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage());

        await service.SearchAsync(
            userId,
            workspaceId,
            "source-specific question",
            category: null,
            limit: 5,
            CancellationToken.None,
            sourceIds);

        Assert.Equal(sourceIds, repository.LastKeywordSourceIds);
        Assert.Equal(sourceIds, repository.LastSemanticSourceIds);
    }

    [Fact]
    public async Task SearchAsync_uses_configured_weighted_reciprocal_rank_fusion()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var keywordOnly = new KnowledgeSearchHit(Guid.NewGuid(), "Keyword", 0, "Keyword result");
        var semanticOnly = new KnowledgeSearchHit(Guid.NewGuid(), "Semantic", 0, "Semantic result");
        var repository = new StubKnowledgeRepository
        {
            KeywordResults = [keywordOnly],
            SemanticResults = [semanticOnly],
        };
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage(),
            new KnowledgeRetrievalOptions { SemanticWeight = 5 });

        var results = await service.SearchAsync(
            userId,
            workspaceId,
            "access policy",
            category: null,
            limit: 2,
            CancellationToken.None);

        Assert.Equal(semanticOnly, results[0]);
        Assert.Equal(keywordOnly, results[1]);
    }

    [Fact]
    public async Task SearchAsync_uses_the_cross_encoder_result_only_when_reranking_is_enabled()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var firstCandidate = new KnowledgeSearchHit(Guid.NewGuid(), "First", 0, "Candidate one");
        var secondCandidate = new KnowledgeSearchHit(Guid.NewGuid(), "Second", 0, "Candidate two");
        var repository = new StubKnowledgeRepository
        {
            KeywordResults = [firstCandidate, secondCandidate],
            SemanticResults = [firstCandidate, secondCandidate],
        };
        var reranker = new StubKnowledgeReranker { RerankedResults = [secondCandidate, firstCandidate] };
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage(),
            new KnowledgeRetrievalOptions
            {
                CandidateMultiplier = 2,
                EnableReranking = true,
            },
            reranker);

        var results = await service.SearchAsync(
            userId,
            workspaceId,
            "access policy",
            category: null,
            limit: 1,
            CancellationToken.None);

        Assert.True(reranker.WasCalled);
        Assert.Equal(2, reranker.Candidates.Count);
        Assert.Equal(1, reranker.Limit);
        Assert.Equal(secondCandidate, Assert.Single(results));
    }

    [Fact]
    public async Task SearchAsync_meets_offline_rag_retrieval_quality_thresholds()
    {
        var fixturePath = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "rag-retrieval-evaluation.json");
        var dataset = JsonSerializer.Deserialize<RagEvaluationDataset>(
            await File.ReadAllTextAsync(fixturePath),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                PropertyNameCaseInsensitive = true,
            }) ?? throw new InvalidOperationException("The RAG evaluation dataset is invalid.");
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var perQueryHits = dataset.Cases.ToDictionary(
            evaluationCase => evaluationCase.Query,
            evaluationCase => evaluationCase.Hits.ToDictionary(
                hit => hit.Id,
                hit => new KnowledgeSearchHit(
                    hit.Id,
                    hit.DocumentName,
                    hit.ChunkOrdinal,
                    hit.Excerpt)),
            StringComparer.OrdinalIgnoreCase);
        var repository = new StubKnowledgeRepository
        {
            KeywordResultsForQuery = query =>
                ResolveResults(query, dataset, perQueryHits, isKeyword: true),
            SemanticResultsForQuery = query =>
                ResolveResults(query, dataset, perQueryHits, isKeyword: false),
        };
        var service = CreateService(
            workspaceId,
            userId,
            WorkspaceRole.Member,
            repository,
            new StubObjectStorage(),
            new KnowledgeRetrievalOptions
            {
                CandidateMultiplier = dataset.CandidateMultiplier,
                ReciprocalRankConstant = dataset.ReciprocalRankConstant,
            });
        var precision = new List<double>();
        var recall = new List<double>();
        var reciprocalRank = new List<double>();
        var normalizedDiscountedGain = new List<double>();

        foreach (var evaluationCase in dataset.Cases)
        {
            var results = await service.SearchAsync(
                userId,
                workspaceId,
                evaluationCase.Query,
                category: null,
                dataset.Cutoff,
                CancellationToken.None);
            var relevantIds = evaluationCase.RelevantHitIds.ToHashSet();
            Assert.NotEmpty(relevantIds);
            var retrievedRelevant = results
                .Take(dataset.Cutoff)
                .Select((hit, index) => (hit, index))
                .Where(item => relevantIds.Contains(item.hit.DocumentId))
                .ToArray();
            precision.Add((double)retrievedRelevant.Length / dataset.Cutoff);
            recall.Add((double)retrievedRelevant.Length / relevantIds.Count);
            reciprocalRank.Add(
                retrievedRelevant.Length == 0 ? 0 : 1d / (retrievedRelevant[0].index + 1));

            var discountedGain = retrievedRelevant.Sum(item => 1d / Math.Log2(item.index + 2));
            var idealGain = Enumerable.Range(0, Math.Min(relevantIds.Count, dataset.Cutoff))
                .Sum(index => 1d / Math.Log2(index + 2));
            normalizedDiscountedGain.Add(idealGain == 0 ? 0 : discountedGain / idealGain);
        }

        var meanPrecision = precision.Average();
        var meanRecall = recall.Average();
        var meanReciprocalRank = reciprocalRank.Average();
        var meanNdcg = normalizedDiscountedGain.Average();
        output.WriteLine(
            "Offline RRF evaluation: P@{0}={1:F3}, Recall@{0}={2:F3}, MRR@{0}={3:F3}, nDCG@{0}={4:F3}",
            dataset.Cutoff,
            meanPrecision,
            meanRecall,
            meanReciprocalRank,
            meanNdcg);

        Assert.True(meanPrecision >= 0.40, $"P@{dataset.Cutoff} was {meanPrecision:F3}.");
        Assert.True(meanRecall >= 0.99, $"Recall@{dataset.Cutoff} was {meanRecall:F3}.");
        Assert.True(meanReciprocalRank >= 0.75, $"MRR@{dataset.Cutoff} was {meanReciprocalRank:F3}.");
        Assert.True(meanNdcg >= 0.80, $"nDCG@{dataset.Cutoff} was {meanNdcg:F3}.");
    }

    [Fact]
    public async Task Ingestion_worker_normalizes_text_and_persists_ordered_chunks()
    {
        var job = new KnowledgeIngestionJob
        {
            WorkspaceId = Guid.NewGuid(),
            DocumentId = Guid.NewGuid(),
            AttemptCount = 1,
        };
        var repository = new StubKnowledgeRepository { JobToClaim = job };
        var storage = new StubObjectStorage();
        var auditRepository = new StubAuditRepository();
        var notificationPublisher = new StubWorkspaceNotificationPublisher();
        var objectKey = $"workspaces/{job.WorkspaceId:D}/documents/{job.DocumentId:D}";
        storage.Objects[objectKey] = Encoding.UTF8.GetBytes("first line\r\nsecond line\rthird line");
        repository.Document = new KnowledgeDocument
        {
            Id = job.DocumentId,
            WorkspaceId = job.WorkspaceId,
            Name = "knowledge.txt",
            ContentType = "text/plain",
        };
        var service = new KnowledgeIngestionService(
            repository,
            storage,
            new StubDocumentTextExtractor(),
            new StubEmbeddingGenerator(512),
            auditRepository,
            notificationPublisher);

        var processed = await service.ProcessNextAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.NotNull(repository.CompletedChunks);
        Assert.NotEmpty(repository.CompletedChunks!);
        Assert.Equal(
            Enumerable.Range(0, repository.CompletedChunks!.Count),
            repository.CompletedChunks.Select(chunk => chunk.Ordinal));
        Assert.All(repository.CompletedChunks, chunk => Assert.Equal(job.WorkspaceId, chunk.WorkspaceId));
        Assert.All(repository.CompletedChunks, chunk =>
        {
            Assert.NotNull(chunk.Embedding);
            Assert.Equal(512, chunk.Embedding!.Memory.Length);
        });
        Assert.Contains("\n", string.Join('\n', repository.CompletedChunks.Select(chunk => chunk.Content)), StringComparison.Ordinal);
        var auditEvent = Assert.Single(auditRepository.Events);
        Assert.Equal(job.WorkspaceId, auditEvent.WorkspaceId);
        Assert.Equal(repository.Document!.UploadedByUserId, auditEvent.ActorUserId);
        Assert.Equal(job.DocumentId.ToString("D"), auditEvent.TargetResource);
        Assert.Equal("DocumentIndexed", auditEvent.Action);
        Assert.Equal("Indexed", auditEvent.Outcome);
        Assert.DoesNotContain(repository.Document.Name, auditEvent.RedactedDetailsJson);
        Assert.Collection(
            notificationPublisher.Notifications,
            processing => Assert.Equal("Processing", processing.Status),
            indexed =>
            {
                Assert.Equal(job.WorkspaceId, indexed.WorkspaceId);
                Assert.Equal(job.DocumentId, indexed.ResourceId);
                Assert.Equal("DocumentProcessing", indexed.EventType);
                Assert.Equal("Indexed", indexed.Status);
            });
        Assert.All(
            notificationPublisher.RecipientUserIds,
            recipient => Assert.Equal(repository.Document!.UploadedByUserId, recipient));
        Assert.All(
            notificationPublisher.NotifyWorkspaceAdministrators,
            notifyAdministrators => Assert.False(notifyAdministrators));
    }

    [Fact]
    public async Task Ingestion_worker_fails_extracted_text_over_limit_before_embedding()
    {
        var job = new KnowledgeIngestionJob
        {
            WorkspaceId = Guid.NewGuid(),
            DocumentId = Guid.NewGuid(),
            AttemptCount = 1,
        };
        var repository = new StubKnowledgeRepository
        {
            JobToClaim = job,
            Document = new KnowledgeDocument
            {
                Id = job.DocumentId,
                WorkspaceId = job.WorkspaceId,
                ContentType = "text/plain",
            },
        };
        var storage = new StubObjectStorage();
        storage.Objects[$"workspaces/{job.WorkspaceId:D}/documents/{job.DocumentId:D}"] = [];
        var auditRepository = new StubAuditRepository();
        var embeddings = new StubEmbeddingGenerator();
        var service = new KnowledgeIngestionService(
            repository,
            storage,
            new StubDocumentTextExtractor(
                new string('x', KnowledgeIngestionService.MaximumExtractedTextCharacters + 1)),
            embeddings,
            auditRepository);

        await service.ProcessNextAsync(CancellationToken.None);

        Assert.Equal(1, repository.FailJobCount);
        Assert.Null(repository.CompletedChunks);
        Assert.Equal(0, embeddings.CallCount);
        Assert.Equal("ExtractionFailed", Assert.Single(auditRepository.Events).FailureClassification);
    }

    [Fact]
    public async Task Ingestion_worker_audits_transient_dependencies_without_document_content()
    {
        var job = new KnowledgeIngestionJob
        {
            WorkspaceId = Guid.NewGuid(),
            DocumentId = Guid.NewGuid(),
            AttemptCount = 1,
        };
        var document = new KnowledgeDocument
        {
            Id = job.DocumentId,
            WorkspaceId = job.WorkspaceId,
            UploadedByUserId = Guid.NewGuid(),
            Name = "private-policy.txt",
            ContentType = "text/plain",
        };
        var repository = new StubKnowledgeRepository
        {
            JobToClaim = job,
            Document = document,
        };
        var auditRepository = new StubAuditRepository();
        var notificationPublisher = new StubWorkspaceNotificationPublisher();
        var service = new KnowledgeIngestionService(
            repository,
            new StubObjectStorage(),
            new StubDocumentTextExtractor(),
            new StubEmbeddingGenerator(),
            auditRepository,
            notificationPublisher);

        var processed = await service.ProcessNextAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.Collection(
            notificationPublisher.Notifications,
            processing => Assert.Equal("Processing", processing.Status),
            retryScheduled => Assert.Equal("RetryScheduled", retryScheduled.Status));
        Assert.All(
            notificationPublisher.RecipientUserIds,
            recipient => Assert.Equal(document.UploadedByUserId, recipient));
        Assert.All(
            notificationPublisher.NotifyWorkspaceAdministrators,
            notifyAdministrators => Assert.False(notifyAdministrators));
        Assert.Equal(1, repository.FailJobCount);
        Assert.NotNull(repository.LastRetryAtUtc);
        var auditEvent = Assert.Single(auditRepository.Events);
        Assert.Equal("DocumentIngestionFailed", auditEvent.Action);
        Assert.Equal("RetryScheduled", auditEvent.Outcome);
        Assert.Equal("DependencyUnavailable", auditEvent.FailureClassification);
        Assert.Equal(document.UploadedByUserId, auditEvent.ActorUserId);
        Assert.DoesNotContain(document.Name, auditEvent.RedactedDetailsJson);
        Assert.DoesNotContain("temporarily unavailable", auditEvent.RedactedDetailsJson);
    }

    private static KnowledgeService CreateService(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        StubKnowledgeRepository repository,
        StubObjectStorage storage,
        KnowledgeRetrievalOptions? retrievalOptions = null,
        StubKnowledgeReranker? reranker = null,
        int embeddingDimensions = 384) =>
        new(
            new StubWorkspaceRepository(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = role,
            }),
            repository,
            storage,
            new StubEmbeddingGenerator(embeddingDimensions),
            reranker ?? new StubKnowledgeReranker(),
            retrievalOptions ?? new KnowledgeRetrievalOptions());

    private static IReadOnlyList<KnowledgeSearchHit> ResolveResults(
        string query,
        RagEvaluationDataset dataset,
        IReadOnlyDictionary<string, Dictionary<Guid, KnowledgeSearchHit>> hitsByQuery,
        bool isKeyword)
    {
        var evaluationCase = dataset.Cases.Single(item =>
            string.Equals(item.Query, query, StringComparison.OrdinalIgnoreCase));
        var rankedIds = isKeyword
            ? evaluationCase.KeywordRankedHitIds
            : evaluationCase.SemanticRankedHitIds;
        return rankedIds.Select(id => hitsByQuery[evaluationCase.Query][id]).ToArray();
    }

    private sealed record RagEvaluationDataset(
        int CandidateMultiplier,
        int ReciprocalRankConstant,
        int Cutoff,
        IReadOnlyList<RagEvaluationCase> Cases);

    private sealed record RagEvaluationCase(
        string Query,
        IReadOnlyList<Guid> RelevantHitIds,
        IReadOnlyList<Guid> KeywordRankedHitIds,
        IReadOnlyList<Guid> SemanticRankedHitIds,
        IReadOnlyList<RagEvaluationHit> Hits);

    private sealed record RagEvaluationHit(
        Guid Id,
        string DocumentName,
        int ChunkOrdinal,
        string Excerpt);

    private sealed class StubKnowledgeReranker : IKnowledgeReranker
    {
        public bool WasCalled { get; private set; }
        public int Limit { get; private set; }
        public IReadOnlyList<KnowledgeSearchHit> Candidates { get; private set; } = [];
        public IReadOnlyList<KnowledgeSearchHit>? RerankedResults { get; init; }

        public Task<IReadOnlyList<KnowledgeSearchHit>> RerankAsync(
            string query,
            IReadOnlyList<KnowledgeSearchHit> candidates,
            int limit,
            CancellationToken cancellationToken)
        {
            WasCalled = true;
            Limit = limit;
            Candidates = candidates;
            return Task.FromResult<IReadOnlyList<KnowledgeSearchHit>>(
                RerankedResults?.Take(limit).ToArray() ?? candidates.Take(limit).ToArray());
        }
    }

    private sealed class StubWorkspaceNotificationPublisher : IWorkspaceNotificationPublisher
    {
        public List<WorkspaceNotification> Notifications { get; } = [];
        public List<Guid> RecipientUserIds { get; } = [];
        public List<bool> NotifyWorkspaceAdministrators { get; } = [];

        public Task PublishAsync(
            WorkspaceNotification notification,
            Guid recipientUserId,
            bool notifyWorkspaceAdministrators,
            CancellationToken cancellationToken)
        {
            Notifications.Add(notification);
            RecipientUserIds.Add(recipientUserId);
            NotifyWorkspaceAdministrators.Add(notifyWorkspaceAdministrators);
            return Task.CompletedTask;
        }
    }

    private sealed class StubAuditRepository : IAuditRepository
    {
        public List<AuditEvent> Events { get; } = [];

        public Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<long> CountAsync(AuditEventFilter filter, CancellationToken cancellationToken) =>
            Task.FromResult(0L);

        public Task<IReadOnlyList<AuditEvent>> ListAsync(
            AuditEventFilter filter,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>([]);
    }

    private sealed class StubKnowledgeRepository : IKnowledgeRepository
    {
        public KnowledgeDocument? Document { get; set; }
        public Exception? AddDocumentFailure { get; init; }
        public List<KnowledgeSource> Sources { get; } = [];
        public KnowledgeIngestionJob? Job { get; private set; }
        public KnowledgeIngestionJob? JobToClaim { get; init; }
        public IReadOnlyList<KnowledgeDocumentChunk>? CompletedChunks { get; private set; }
        public int FailJobCount { get; private set; }
        public DateTime? LastRetryAtUtc { get; private set; }
        public Guid LastSearchWorkspaceId { get; private set; }
        public bool LastIncludePrivateDocuments { get; private set; }
        public string? LastSearchCategory { get; private set; }
        public string LastSearchQuery { get; private set; } = string.Empty;
        public int LastSemanticEmbeddingDimensions { get; private set; }
        public IReadOnlyCollection<Guid>? LastKeywordSourceIds { get; private set; }
        public IReadOnlyCollection<Guid>? LastSemanticSourceIds { get; private set; }
        public IReadOnlyList<KnowledgeSearchHit> KeywordResults { get; init; } = [];
        public IReadOnlyList<KnowledgeSearchHit> SemanticResults { get; init; } = [];
        public Func<string, IReadOnlyList<KnowledgeSearchHit>>? KeywordResultsForQuery { get; init; }
        public Func<string, IReadOnlyList<KnowledgeSearchHit>>? SemanticResultsForQuery { get; init; }

        public Task<KnowledgeDocument?> GetCurrentSourceDocumentAsync(
            Guid sourceId,
            string sourceRecordId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Document is { IsCurrent: true } document &&
                            document.SourceId == sourceId &&
                            document.SourceRecordId == sourceRecordId
                ? document
                : null);

        public Task AddSourceAsync(KnowledgeSource source, CancellationToken cancellationToken)
        {
            Sources.Add(source);
            return Task.CompletedTask;
        }

        public Task<KnowledgeSource?> GetSourceByIdAsync(
            Guid workspaceId,
            Guid sourceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Sources.FirstOrDefault(source =>
                source.WorkspaceId == workspaceId && source.Id == sourceId));

        public Task<KnowledgeSource?> GetSourceByConnectionAsync(
            Guid integrationConnectionId,
            string providerSourceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Sources.FirstOrDefault(source =>
                source.IntegrationConnectionId == integrationConnectionId &&
                source.ProviderSourceId == providerSourceId));

        public Task<IReadOnlyList<KnowledgeSource>> ListSourcesAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KnowledgeSource>>(Sources
                .Where(source =>
                    source.WorkspaceId == workspaceId &&
                    source.UserId == userId)
                .ToList());

        public Task UpdateSourceAsync(KnowledgeSource source, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<KnowledgeSource?> ClaimNextSourceAsync(
            DateTime nowUtc,
            DateTime leaseExpiresAtUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult<KnowledgeSource?>(null);

        public Task<bool> IsClaimCurrentAsync(
            Guid sourceId,
            Guid leaseId,
            DateTime nowUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> CompleteClaimedSourceAsync(
            KnowledgeSource source,
            Guid leaseId,
            DateTime nowUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult(true);

        public Task DeactivateSourcesForIntegrationAsync(
            Guid integrationConnectionId,
            DateTime updatedAtUtc,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task AddDocumentAsync(
            KnowledgeDocument document,
            KnowledgeIngestionJob ingestionJob,
            CancellationToken cancellationToken)
        {
            if (AddDocumentFailure is not null)
            {
                return Task.FromException(AddDocumentFailure);
            }

            Document = document;
            Job = ingestionJob;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<KnowledgeDocument>> ListDocumentsAsync(
            Guid workspaceId,
            Guid userId,
            bool includePrivateDocuments,
            string? category,
            int skip,
            int take,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KnowledgeDocument>>(
                Document is not null && Document.WorkspaceId == workspaceId ? [Document] : []);

        public Task<KnowledgeDocument?> GetDocumentByIdAsync(
            Guid workspaceId,
            Guid documentId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Document is { } document &&
                            document.WorkspaceId == workspaceId &&
                            document.Id == documentId
                ? document
                : null);

        public Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
            Guid workspaceId,
            Guid userId,
            bool includePrivateDocuments,
            string query,
            string? category,
            int limit,
            CancellationToken cancellationToken,
            IReadOnlyCollection<Guid>? sourceIds = null)
        {
            LastSearchWorkspaceId = workspaceId;
            LastIncludePrivateDocuments = includePrivateDocuments;
            LastSearchCategory = category;
            LastSearchQuery = query;
            LastKeywordSourceIds = sourceIds;
            return Task.FromResult(KeywordResultsForQuery?.Invoke(query) ?? KeywordResults);
        }

        public Task<IReadOnlyList<KnowledgeSearchHit>> SearchSemanticAsync(
            Guid workspaceId,
            Guid userId,
            bool includePrivateDocuments,
            Vector queryEmbedding,
            string? category,
            int limit,
            CancellationToken cancellationToken,
            IReadOnlyCollection<Guid>? sourceIds = null)
        {
            LastIncludePrivateDocuments = includePrivateDocuments;
            LastSearchCategory = category;
            LastSemanticEmbeddingDimensions = queryEmbedding.Memory.Length;
            LastSemanticSourceIds = sourceIds;
            return Task.FromResult(SemanticResultsForQuery?.Invoke(LastSearchQuery) ?? SemanticResults);
        }

        public Task<KnowledgeIngestionJob?> ClaimNextJobAsync(
            DateTime nowUtc,
            DateTime leaseExpiresAtUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult(JobToClaim);

        public Task<(long Ingestion, long Sources)> GetQueueDepthsAsync(
            DateTime nowUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult((0L, 0L));

        public Task QueueReindexAsync(
            Guid workspaceId,
            Guid documentId,
            DateTime queuedAtUtc,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task DeleteDocumentAsync(
            Guid workspaceId,
            Guid documentId,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task CompleteJobAsync(
            Guid jobId,
            IReadOnlyList<KnowledgeDocumentChunk> chunks,
            DateTime indexedAtUtc,
            CancellationToken cancellationToken)
        {
            CompletedChunks = chunks;
            return Task.CompletedTask;
        }

        public Task FailJobAsync(
            Guid jobId,
            string safeError,
            DateTime? retryAtUtc,
            int maximumAttempts,
            CancellationToken cancellationToken)
        {
            FailJobCount++;
            LastRetryAtUtc = retryAtUtc;
            return Task.CompletedTask;
        }
    }

    private sealed class StubDocumentTextExtractor(string? extractedText = null) : IDocumentTextExtractor
    {
        public string Extract(string contentType, Stream content)
        {
            if (extractedText is not null)
            {
                return extractedText;
            }

            using var reader = new StreamReader(content, Encoding.UTF8, leaveOpen: true);
            return reader.ReadToEnd();
        }
    }

    private sealed class StubEmbeddingGenerator(int dimensions = 384) : ITextEmbeddingGenerator
    {
        public string ModelId => "stub-model";
        public int Dimensions => dimensions;
        public int CallCount { get; private set; }

        public Task<IReadOnlyList<Vector>> GenerateAsync(
            IReadOnlyList<string> texts,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult<IReadOnlyList<Vector>>(
                texts.Select(_ => new Vector(new float[Dimensions])).ToList());
        }
    }

    private sealed class StubObjectStorage : IObjectStorage
    {
        public Dictionary<string, byte[]> Objects { get; } = [];

        public async Task StoreAsync(
            string objectKey,
            Stream content,
            long contentLength,
            string contentType,
            CancellationToken cancellationToken)
        {
            await using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            Assert.Equal(contentLength, buffer.Length);
            Objects[objectKey] = buffer.ToArray();
        }

        public Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Objects.TryGetValue(objectKey, out var bytes)
                ? Task.FromResult<Stream>(new MemoryStream(bytes, writable: false))
                : Task.FromException<Stream>(new IOException("Missing test object."));
        }

        public Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
        {
            Objects.Remove(objectKey);
            return Task.CompletedTask;
        }
    }

    private sealed class StubWorkspaceRepository(WorkspaceMember? member) : IWorkspaceRepository
    {
        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<Workspace?>(null);

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Workspace>>([]);

        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(member?.WorkspaceId == workspaceId && member.UserId == userId ? member : null);

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkspaceMember>>([]);

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task AddMemberAsync(WorkspaceMember workspaceMember, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task UpdateMemberAsync(WorkspaceMember workspaceMember, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RemoveMemberAsync(WorkspaceMember workspaceMember, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceInvitation?>(null);

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(
            Guid workspaceId,
            string email,
            CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceInvitation?>(null);

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(
            string email,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkspaceInvitation>>([]);

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
