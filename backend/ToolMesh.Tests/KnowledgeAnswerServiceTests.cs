using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;

namespace ToolMesh.Tests;

public sealed class KnowledgeAnswerServiceTests
{
    [Fact]
    public async Task RunAsync_persists_grounded_retrieval_evaluation_metrics()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var relevantDocumentId = Guid.NewGuid();
        var hit = new KnowledgeSearchHit(
            relevantDocumentId,
            "Access policy",
            0,
            "Administrators approve access.");
        var repository = new RagEvaluationRepositoryStub();
        var service = new KnowledgeRagEvaluationService(
            new KnowledgeServiceStub([hit]),
            new KnowledgeAnswerService(
                new KnowledgeServiceStub([hit]),
                new AnswerGeneratorStub("Administrators approve access [C1]."),
                new AnswerTraceRepositoryStub(),
                new QueryPlannerStub(),
                new KnowledgeRetrievalOptions(),
                new WorkspaceRepositoryStub()),
            repository,
            new WorkspaceRepositoryStub());

        var result = await service.RunAsync(
            userId,
            workspaceId,
            new RunKnowledgeRagEvaluationRequest(
                [new KnowledgeRagEvaluationCaseRequest(
                    "Who approves access?",
                    [relevantDocumentId])]),
            CancellationToken.None);

        Assert.Equal(1, result.CaseCount);
        Assert.Equal(1d, result.ContextPrecisionAtK);
        Assert.Equal(1d, result.ContextRecallAtK);
        Assert.Equal(1d, result.MeanReciprocalRank);
        Assert.Equal(1d, result.CitationPrecision);
        Assert.Equal(1d, result.CitationRecall);
        Assert.Equal(1d, result.GroundedAnswerRate);
        Assert.NotEqual(Guid.Empty, repository.Evaluation?.Id);
    }

    [Fact]
    public async Task AskAsync_passes_agent_source_allowlist_to_hybrid_search()
    {
        var sourceId = Guid.NewGuid();
        var knowledge = new KnowledgeServiceStub([]);
        var service = CreateAnswerService(
            knowledge,
            new AnswerGeneratorStub(),
            new AnswerTraceRepositoryStub());

        await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "What does this source say?",
            CancellationToken.None,
            [sourceId]);

        Assert.Equal([sourceId], knowledge.SourceIds);
    }

    [Fact]
    public async Task AskAsync_returns_uncertainty_without_calling_model_when_no_evidence_exists()
    {
        var knowledge = new KnowledgeServiceStub([]);
        var generator = new AnswerGeneratorStub();
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = CreateAnswerService(knowledge, generator, traceRepository);

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "What does the policy say?",
            CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Empty(answer.Citations);
        Assert.Contains("couldn't find", answer.Answer, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, generator.CallCount);
        Assert.Equal("insufficient_evidence", traceRepository.ResultCode);
        Assert.Empty(traceRepository.Citations);
        Assert.Equal(traceRepository.TraceId, answer.TraceId);
    }

    [Fact]
    public async Task AskAsync_returns_only_citations_from_authorized_search_results()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "Administrators approve access.",
            "Notion",
            "page-42",
            "https://www.notion.so/page-42");
        var generator = new AnswerGeneratorStub("Admins approve access [C1] [C99].");
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            generator,
            traceRepository,
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who approves access?",
            CancellationToken.None);

        Assert.True(answer.IsGrounded);
        Assert.Single(answer.Citations);
        Assert.Equal("C1", answer.Citations[0].CitationId);
        Assert.Equal("Notion", answer.Citations[0].SourceType);
        Assert.Equal("page-42", answer.Citations[0].SourceId);
        Assert.Equal("https://www.notion.so/page-42", answer.Citations[0].SourceUri);
        Assert.Contains("[C1]", answer.Answer, StringComparison.Ordinal);
        Assert.DoesNotContain("[C99]", answer.Answer, StringComparison.Ordinal);
        Assert.Equal("Who approves access?", generator.Question);
        Assert.Equal("grounded", traceRepository.ResultCode);
        Assert.Equal(hit.DocumentId, traceRepository.Citations.Single().DocumentId);
        Assert.Equal("page-42", traceRepository.Citations.Single().SourceId);
        Assert.Equal(traceRepository.TraceId, answer.TraceId);
        Assert.Equal(1, generator.VerificationCallCount);
        Assert.Equal("Admins approve access [C1].", generator.VerifiedAnswer);
        Assert.Equal("C1", Assert.Single(generator.VerificationCitations).CitationId);
    }

    [Fact]
    public async Task AskAsync_attaches_citations_written_after_the_full_stop_to_their_sentence()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Release policy",
            0,
            "Hotfixes require approval from the on-call lead. Releases ship on Tuesdays.");
        var generator = new AnswerGeneratorStub(
            "The on-call lead approves hotfixes. [C1] Releases ship on Tuesdays. [C1]");
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = CreateAnswerService(new KnowledgeServiceStub([hit]), generator, traceRepository);

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who approves hotfixes?",
            CancellationToken.None);

        Assert.True(answer.IsGrounded);
        Assert.Equal("grounded", traceRepository.ResultCode);
        Assert.Equal(
            "The on-call lead approves hotfixes [C1]. Releases ship on Tuesdays [C1].",
            generator.VerifiedAnswer);
    }

    [Fact]
    public async Task AskAsync_rejects_a_claim_that_is_not_supported_by_its_valid_citation()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "Administrators approve access.");
        var generator = new AnswerGeneratorStub("Guests receive permanent access [C1].")
        {
            IsEvidenceSupported = false,
        };
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = CreateAnswerService(
            new KnowledgeServiceStub([hit]),
            generator,
            traceRepository);

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who can access this?",
            CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Empty(answer.Citations);
        Assert.DoesNotContain("Guests receive", answer.Answer, StringComparison.Ordinal);
        Assert.Equal("unsupported_claims", traceRepository.ResultCode);
        Assert.Single(traceRepository.Citations);
        Assert.Equal(1, generator.VerificationCallCount);
    }

    [Fact]
    public async Task AskAsync_does_not_verify_an_answer_without_valid_citation_coverage()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "Administrators approve access.");
        var generator = new AnswerGeneratorStub("Guests receive permanent access.");
        var service = CreateAnswerService(
            new KnowledgeServiceStub([hit]),
            generator,
            new AnswerTraceRepositoryStub());

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who can access this?",
            CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Equal(0, generator.VerificationCallCount);
    }

    [Fact]
    public async Task AskAsync_rejects_questions_outside_the_bounded_input_size()
    {
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([]),
            new AnswerGeneratorStub(),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.AskAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                new string('q', 201),
                CancellationToken.None));
    }

    [Fact]
    public async Task AskAsync_does_not_label_an_uncited_model_response_as_grounded()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "Administrators approve access.");
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            new AnswerGeneratorStub("Admins approve access."),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who approves access?",
            CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Empty(answer.Citations);
        Assert.Contains("verifiable citation", answer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AskAsync_retries_once_when_the_first_answer_lacks_citations_and_still_verifies_the_retry()
    {
        var hit = new KnowledgeSearchHit(Guid.NewGuid(), "Access policy", 2, "Administrators approve access.");
        var generator = new RetryingAnswerGenerator(
            "The policy says:\n* Administrators approve access",
            "Administrators approve access [C1].");
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            generator,
            traceRepository,
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(Guid.NewGuid(), Guid.NewGuid(), "Who approves access?", CancellationToken.None);

        Assert.True(answer.IsGrounded);
        Assert.Equal("Administrators approve access [C1].", answer.Answer);
        Assert.Equal("The policy says:\n* Administrators approve access", generator.RejectedAnswer);
        Assert.Equal(1, generator.VerificationCallCount);
        Assert.Equal("grounded", traceRepository.ResultCode);
    }

    [Fact]
    public async Task AskAsync_gives_up_after_one_retry_without_citations()
    {
        var hit = new KnowledgeSearchHit(Guid.NewGuid(), "Access policy", 2, "Administrators approve access.");
        var generator = new AnswerGeneratorStub("Admins approve access.");
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            generator,
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(Guid.NewGuid(), Guid.NewGuid(), "Who approves access?", CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Equal(2, generator.CallCount);
        Assert.Equal(0, generator.VerificationCallCount);
    }

    [Fact]
    public async Task AskAsync_keeps_only_individually_verified_sentences_with_a_visible_note()
    {
        var hit = new KnowledgeSearchHit(Guid.NewGuid(), "Access policy", 2, "Administrators approve access.");
        var generator = new SelectiveVerifier(
            "Administrators approve access [C1]. Guests receive permanent access [C1].",
            supported: "Administrators approve access [C1].");
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            generator,
            traceRepository,
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(Guid.NewGuid(), Guid.NewGuid(), "Who approves access?", CancellationToken.None);

        Assert.True(answer.IsGrounded);
        Assert.StartsWith("Administrators approve access [C1].", answer.Answer, StringComparison.Ordinal);
        Assert.DoesNotContain("Guests", answer.Answer, StringComparison.Ordinal);
        Assert.Contains("could not be verified", answer.Answer, StringComparison.Ordinal);
        Assert.Equal("C1", Assert.Single(answer.Citations).CitationId);
    }

    private sealed class SelectiveVerifier(string answer, string supported) : IKnowledgeAnswerGenerator
    {
        public Task<string> GenerateAsync(
            string question,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken) => Task.FromResult(answer);

        public Task<bool> VerifyEvidenceAsync(
            string question,
            string candidate,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken) =>
            Task.FromResult(candidate == supported && citations.Count == 1);
    }

    private sealed class RetryingAnswerGenerator(string first, string retry) : IKnowledgeAnswerGenerator
    {
        public string? RejectedAnswer { get; private set; }
        public int VerificationCallCount { get; private set; }

        public Task<string> GenerateAsync(
            string question,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken) => Task.FromResult(first);

        public Task<string> RegenerateWithCitationsAsync(
            string question,
            IReadOnlyList<KnowledgeCitationDto> citations,
            string rejectedAnswer,
            CancellationToken cancellationToken)
        {
            RejectedAnswer = rejectedAnswer;
            return Task.FromResult(retry);
        }

        public Task<bool> VerifyEvidenceAsync(
            string question,
            string answer,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken)
        {
            VerificationCallCount++;
            return Task.FromResult(true);
        }
    }

    [Fact]
    public async Task AskAsync_rejects_an_answer_with_any_uncited_sentence()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "Administrators approve access.");
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            new AnswerGeneratorStub(
                "Administrators approve access [C1]. Guests receive permanent access."),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who can access this?",
            CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Empty(answer.Citations);
        Assert.DoesNotContain("Guests receive", answer.Answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AskAsync_returns_insufficient_evidence_when_model_requests_fallback()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "This passage does not answer the question.");
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            new AnswerGeneratorStub("INSUFFICIENT_EVIDENCE"),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "What is the support phone number?",
            CancellationToken.None);

        Assert.False(answer.IsGrounded);
        Assert.Empty(answer.Citations);
        Assert.Contains("couldn't find", answer.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AskAsync_records_retrieval_references_when_model_is_unavailable()
    {
        var hit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Access policy",
            2,
            "Administrators approve access.");
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            new UnavailableAnswerGenerator(),
            traceRepository,
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        await Assert.ThrowsAsync<IOException>(() =>
            service.AskAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Who approves access?",
                CancellationToken.None));

        Assert.Equal("model_unavailable", traceRepository.ResultCode);
        Assert.Equal(hit.DocumentId, traceRepository.Citations.Single().DocumentId);
    }

    [Fact]
    public async Task AskAsync_records_trace_when_initial_retrieval_is_unavailable()
    {
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = CreateAnswerService(
            new KnowledgeServiceStub([], searchException: new IOException("Embedding service unavailable.")),
            new AnswerGeneratorStub(),
            traceRepository);

        await Assert.ThrowsAsync<IOException>(() =>
            service.AskAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "What does the policy require?",
                CancellationToken.None));

        Assert.Equal("retrieval_unavailable", traceRepository.ResultCode);
        Assert.Empty(traceRepository.Citations);
    }

    [Fact]
    public async Task AskAsync_records_trace_when_initial_retrieval_times_out()
    {
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = CreateAnswerService(
            new KnowledgeServiceStub([], searchException: new TaskCanceledException("HTTP timeout.")),
            new AnswerGeneratorStub(),
            traceRepository);

        var exception = await Assert.ThrowsAsync<IOException>(() =>
            service.AskAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "What does the policy require?",
                CancellationToken.None));

        Assert.Contains("timed out", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("retrieval_unavailable", traceRepository.ResultCode);
    }

    [Fact]
    public async Task AskAsync_does_not_record_caller_cancellation_as_a_service_failure()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = CreateAnswerService(
            new KnowledgeServiceStub([], searchException: new TaskCanceledException("Request canceled.")),
            new AnswerGeneratorStub(),
            traceRepository);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.AskAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "What does the policy require?",
                cancellation.Token));

        Assert.Null(traceRepository.ResultCode);
    }

    [Fact]
    public async Task AskAsync_refines_sparse_retrieval_with_a_bounded_number_of_acl_checked_searches()
    {
        var initialHit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Initial",
            0,
            "Initial evidence.");
        var firstRefinementHit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Refined A",
            0,
            "Additional evidence A.");
        var secondRefinementHit = new KnowledgeSearchHit(
            Guid.NewGuid(),
            "Refined B",
            0,
            "Additional evidence B.");
        var knowledge = new KnowledgeServiceStub(
            [initialHit],
            new Dictionary<string, IReadOnlyList<KnowledgeSearchHit>>(StringComparer.OrdinalIgnoreCase)
            {
                ["access permissions policy"] = [firstRefinementHit],
                ["who can approve"] = [secondRefinementHit],
            });
        var generator = new AnswerGeneratorStub("Evidence summary [C1].");
        var planner = new QueryPlannerStub(
            ["access permissions policy", "who can approve", "a third unexecuted query"]);
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = new KnowledgeAnswerService(
            knowledge,
            generator,
            traceRepository,
            planner,
            new KnowledgeRetrievalOptions
            {
                MinimumResultsBeforeRefinement = 4,
                MaximumRefinementQueries = 2,
            },
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Who approves access?",
            CancellationToken.None);

        Assert.True(answer.IsGrounded);
        Assert.Equal(2, planner.MaximumQueries);
        Assert.Equal(1, planner.CallCount);
        Assert.Equal(
            new[] { "Who approves access?", "access permissions policy", "who can approve" },
            knowledge.Queries);
        Assert.Equal(3, generator.Citations.Count);
        Assert.Equal(3, traceRepository.Citations.Count);
    }

    [Fact]
    public async Task ListRecentTracesAsync_returns_only_safe_references_for_current_workspace_member()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var traceRepository = new AnswerTraceRepositoryStub
        {
            RecentTraces =
            [
                new KnowledgeRetrievalTrace
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    UserId = userId,
                    IsGrounded = true,
                    ResultCode = "grounded",
                    CreatedAtUtc = DateTime.UtcNow,
                    Citations =
                    [
                        new KnowledgeRetrievalTraceCitation
                        {
                            CitationId = "C1",
                            DocumentId = documentId,
                            SourceType = "Notion",
                            SourceId = "page-42",
                            ChunkOrdinal = 3,
                        },
                    ],
                },
            ],
        };
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([]),
            new AnswerGeneratorStub(),
            traceRepository,
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var trace = Assert.Single(await service.ListRecentTracesAsync(
            userId,
            workspaceId,
            limit: 25,
            CancellationToken.None));

        Assert.True(trace.IsGrounded);
        Assert.Equal("grounded", trace.ResultCode);
        Assert.Equal(documentId, Assert.Single(trace.Citations).DocumentId);
        Assert.Equal("page-42", trace.Citations[0].SourceId);
        var serialized = System.Text.Json.JsonSerializer.Serialize(trace);
        Assert.DoesNotContain("question", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("answer", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("excerpt", serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ListRecentTracesAsync_requires_current_workspace_membership()
    {
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([]),
            new AnswerGeneratorStub(),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub(hasMembership: false));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ListRecentTracesAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                limit: 25,
                CancellationToken.None));
    }

    [Fact]
    public async Task ListRecentTracesAsync_rejects_unbounded_limits()
    {
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([]),
            new AnswerGeneratorStub(),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            service.ListRecentTracesAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                limit: 51,
                CancellationToken.None));
    }

    private static KnowledgeAnswerService CreateAnswerService(
        IKnowledgeService knowledgeService,
        IKnowledgeAnswerGenerator answerGenerator,
        AnswerTraceRepositoryStub traceRepository) =>
        new(
            knowledgeService,
            answerGenerator,
            traceRepository,
            new QueryPlannerStub(),
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

    private sealed class WorkspaceRepositoryStub(bool hasMembership = true) : IWorkspaceRepository
    {
        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<Workspace?>(null);

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Workspace>>([]);

        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(hasMembership
                ? new WorkspaceMember { WorkspaceId = workspaceId, UserId = userId }
                : null);

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkspaceMember>>([]);

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(
            Guid invitationId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(
            Guid workspaceId,
            string email,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(
            string email,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class KnowledgeServiceStub(
        IReadOnlyList<KnowledgeSearchHit> hits,
        IReadOnlyDictionary<string, IReadOnlyList<KnowledgeSearchHit>>? searchResultsByQuery = null,
        Exception? searchException = null)
        : IKnowledgeService
    {
        public List<string> Queries { get; } = [];
        public IReadOnlyCollection<Guid>? SourceIds { get; private set; }

        public Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
            Guid userId,
            Guid workspaceId,
            string query,
            string? category,
            int limit,
            CancellationToken cancellationToken,
            IReadOnlyCollection<Guid>? sourceIds = null)
        {
            Queries.Add(query);
            SourceIds = sourceIds;
            if (searchException is not null)
            {
                return Task.FromException<IReadOnlyList<KnowledgeSearchHit>>(searchException);
            }

            return Task.FromResult(
                searchResultsByQuery is not null &&
                searchResultsByQuery.TryGetValue(query, out var queryHits)
                    ? queryHits
                    : hits);
        }

        public Task<KnowledgeDocumentDto> UploadAsync(
            Guid userId,
            Guid workspaceId,
            string fileName,
            string contentType,
            string category,
            bool isPrivate,
            Stream content,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(
            Guid userId,
            Guid workspaceId,
            string? category,
            int page,
            int pageSize,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ReindexAsync(
            Guid userId,
            Guid workspaceId,
            Guid documentId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(
            Guid userId,
            Guid workspaceId,
            Guid documentId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class AnswerGeneratorStub(string answer = "Answer [C1].") : IKnowledgeAnswerGenerator
    {
        public int CallCount { get; private set; }
        public int VerificationCallCount { get; private set; }
        public string? Question { get; private set; }
        public IReadOnlyList<KnowledgeCitationDto> Citations { get; private set; } = [];
        public string? VerifiedAnswer { get; private set; }
        public IReadOnlyList<KnowledgeCitationDto> VerificationCitations { get; private set; } = [];
        public bool IsEvidenceSupported { get; init; } = true;

        public Task<string> GenerateAsync(
            string question,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken)
        {
            CallCount++;
            Question = question;
            Citations = citations;
            return Task.FromResult(answer);
        }

        public Task<bool> VerifyEvidenceAsync(
            string question,
            string answer,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken)
        {
            VerificationCallCount++;
            VerifiedAnswer = answer;
            VerificationCitations = citations;
            return Task.FromResult(IsEvidenceSupported);
        }
    }

    private sealed class QueryPlannerStub(IReadOnlyList<string>? refinements = null) : IKnowledgeQueryPlanner
    {
        public int CallCount { get; private set; }
        public int MaximumQueries { get; private set; }
        public bool Fail { get; init; }

        public Task<IReadOnlyList<string>> PlanRefinementsAsync(
            string question,
            IReadOnlyList<KnowledgeSearchHit> initialResults,
            int maximumQueries,
            CancellationToken cancellationToken)
        {
            CallCount++;
            MaximumQueries = maximumQueries;
            return Fail
                ? Task.FromException<IReadOnlyList<string>>(new IOException("The query-planning model returned invalid JSON."))
                : Task.FromResult(refinements ?? Array.Empty<string>());
        }
    }

    [Fact]
    public async Task AskAsync_answers_from_initial_evidence_when_query_refinement_fails()
    {
        var hit = new KnowledgeSearchHit(Guid.NewGuid(), "Release policy", 0, "Releases ship every second Tuesday.");
        var planner = new QueryPlannerStub { Fail = true };
        var traceRepository = new AnswerTraceRepositoryStub();
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([hit]),
            new AnswerGeneratorStub("Releases ship every second Tuesday [C1]."),
            traceRepository,
            planner,
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        var answer = await service.AskAsync(Guid.NewGuid(), Guid.NewGuid(), "When do releases ship?", CancellationToken.None);

        Assert.Equal(1, planner.CallCount);
        Assert.True(answer.IsGrounded);
        Assert.Equal("grounded", traceRepository.ResultCode);
    }

    [Fact]
    public async Task AskAsync_still_reports_planner_failure_when_there_is_no_initial_evidence()
    {
        var service = new KnowledgeAnswerService(
            new KnowledgeServiceStub([]),
            new AnswerGeneratorStub("unused"),
            new AnswerTraceRepositoryStub(),
            new QueryPlannerStub { Fail = true },
            new KnowledgeRetrievalOptions(),
            new WorkspaceRepositoryStub());

        await Assert.ThrowsAsync<IOException>(() =>
            service.AskAsync(Guid.NewGuid(), Guid.NewGuid(), "When do releases ship?", CancellationToken.None));
    }

    private sealed class UnavailableAnswerGenerator : IKnowledgeAnswerGenerator
    {
        public Task<string> GenerateAsync(
            string question,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken) =>
            Task.FromException<string>(new IOException("The model is unavailable."));

        public Task<bool> VerifyEvidenceAsync(
            string question,
            string answer,
            IReadOnlyList<KnowledgeCitationDto> citations,
            CancellationToken cancellationToken) =>
            Task.FromException<bool>(new IOException("The model is unavailable."));
    }

    private sealed class RagEvaluationRepositoryStub : IKnowledgeRagEvaluationRepository
    {
        public KnowledgeRagEvaluation? Evaluation { get; private set; }

        public Task<KnowledgeRagEvaluation> AddAsync(
            KnowledgeRagEvaluation evaluation,
            CancellationToken cancellationToken)
        {
            Evaluation = evaluation;
            return Task.FromResult(evaluation);
        }

        public Task<IReadOnlyList<KnowledgeRagEvaluation>> ListAsync(
            Guid workspaceId,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KnowledgeRagEvaluation>>(
                Evaluation is null || Evaluation.WorkspaceId != workspaceId
                    ? []
                    : [Evaluation]);
    }

    private sealed class AnswerTraceRepositoryStub : IKnowledgeAnswerTraceRepository
    {
        public Guid TraceId { get; } = Guid.NewGuid();
        public string? ResultCode { get; private set; }
        public IReadOnlyList<KnowledgeRetrievalTraceCitation> Citations { get; private set; } = [];
        public IReadOnlyList<KnowledgeRetrievalTrace> RecentTraces { get; init; } = [];

        public Task<IReadOnlyList<KnowledgeRetrievalTrace>> ListRecentAsync(
            Guid workspaceId,
            Guid userId,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KnowledgeRetrievalTrace>>(
                RecentTraces
                    .Where(trace => trace.WorkspaceId == workspaceId && trace.UserId == userId)
                    .Take(limit)
                    .ToArray());

        public Task<Guid> RecordAsync(
            Guid workspaceId,
            Guid userId,
            bool isGrounded,
            string resultCode,
            IReadOnlyList<KnowledgeRetrievalTraceCitation> citations,
            CancellationToken cancellationToken)
        {
            ResultCode = resultCode;
            Citations = citations;
            return Task.FromResult(TraceId);
        }
    }
}
