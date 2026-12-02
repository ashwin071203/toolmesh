using System.Diagnostics;
using System.Text.RegularExpressions;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;
using ToolMesh.Domain;

namespace ToolMesh.Application;

public sealed partial class KnowledgeAnswerService(
    IKnowledgeService knowledgeService,
    IKnowledgeAnswerGenerator answerGenerator,
    IKnowledgeAnswerTraceRepository traceRepository,
    IKnowledgeQueryPlanner queryPlanner,
    KnowledgeRetrievalOptions retrievalOptions,
    IWorkspaceRepository workspaceRepository) : IKnowledgeAnswerService
{
    private const int MaximumQuestionLength = 200;
    private const int MaximumCitations = 8;
    private const string InsufficientEvidenceMarker = "INSUFFICIENT_EVIDENCE";
    private const string InsufficientEvidenceAnswer =
        "I couldn't find indexed evidence in this workspace to answer that question.";
    private const string UncitedAnswer =
        "I couldn't produce an answer with a verifiable citation from the retrieved evidence.";
    private const string UnsupportedAnswer =
        "I couldn't verify that the retrieved evidence supports a complete answer.";
    internal const string PartiallyVerifiedNote =
        "(Some statements were left out because they could not be verified against the sources.)";
    private const string GroundedResult = "grounded";
    private const string UngroundedResult = "ungrounded";
    private const string UnsupportedClaimsResult = "unsupported_claims";
    private const string InsufficientEvidenceResult = "insufficient_evidence";
    private const string ModelInsufficientEvidenceResult = "model_insufficient_evidence";
    private const string ModelUnavailableResult = "model_unavailable";
    private const string RetrievalUnavailableResult = "retrieval_unavailable";
    private const int MaximumTracePageSize = 50;

    public async Task<KnowledgeAnswerDto> AskAsync(
        Guid userId,
        Guid workspaceId,
        string question,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            throw new KnowledgeValidationException(
                $"Question must be between 2 and {MaximumQuestionLength} characters.");
        }

        var normalizedQuestion = question.Trim();
        if (normalizedQuestion.Length is < 2 or > MaximumQuestionLength)
        {
            throw new KnowledgeValidationException(
                $"Question must be between 2 and {MaximumQuestionLength} characters.");
        }

        IReadOnlyList<KnowledgeSearchHit> initialHits;
        try
        {
            initialHits = await SearchWithTelemetryAsync(
                userId,
                workspaceId,
                normalizedQuestion,
                cancellationToken,
                sourceIds);
        }
        catch (IOException)
        {
            await RecordTraceAsync(
                userId,
                workspaceId,
                [],
                isGrounded: false,
                resultCode: RetrievalUnavailableResult,
                cancellationToken: cancellationToken);
            throw;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            await RecordTraceAsync(
                userId,
                workspaceId,
                [],
                isGrounded: false,
                resultCode: RetrievalUnavailableResult,
                cancellationToken: cancellationToken);
            throw new IOException("The knowledge retrieval service timed out.", exception);
        }

        var retrievalSets = new List<IReadOnlyList<KnowledgeSearchHit>> { initialHits };
        if (initialHits.Count < retrievalOptions.MinimumResultsBeforeRefinement &&
            retrievalOptions.MaximumRefinementQueries > 0)
        {
            IReadOnlyList<string> refinements;
            try
            {
                refinements = await queryPlanner.PlanRefinementsAsync(
                    normalizedQuestion,
                    initialHits,
                    retrievalOptions.MaximumRefinementQueries,
                    cancellationToken);
            }
            catch (IOException) when (initialHits.Count > 0)
            {
                // Refinement only broadens sparse results. When the initial ACL-checked
                // search already found evidence, answer from it rather than failing the
                // whole request because the planner returned malformed output.
                refinements = Array.Empty<string>();
            }
            catch (IOException)
            {
                await RecordTraceAsync(
                    userId,
                    workspaceId,
                    BuildCitations(initialHits, retrievalOptions.MaximumContextCharacters),
                    isGrounded: false,
                    resultCode: ModelUnavailableResult,
                    cancellationToken: cancellationToken);
                throw;
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                await RecordTraceAsync(
                    userId,
                    workspaceId,
                    BuildCitations(initialHits, retrievalOptions.MaximumContextCharacters),
                    isGrounded: false,
                    resultCode: ModelUnavailableResult,
                    cancellationToken: cancellationToken);
                throw new IOException("The knowledge query planner timed out.", exception);
            }

            var seenQueries = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                normalizedQuestion
            };
            foreach (var candidate in refinements.Take(retrievalOptions.MaximumRefinementQueries))
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                var refinedQuery = candidate.Trim();
                if (refinedQuery.Length is < 2 or > MaximumQuestionLength ||
                    !seenQueries.Add(refinedQuery))
                {
                    continue;
                }

                try
                {
                    retrievalSets.Add(await SearchWithTelemetryAsync(
                        userId,
                        workspaceId,
                        refinedQuery,
                        cancellationToken,
                        sourceIds));
                }
                catch (IOException)
                {
                    var partialResults = RankRefinedResults(
                        retrievalSets,
                        retrievalOptions.ReciprocalRankConstant,
                        MaximumCitations);
                    await RecordTraceAsync(
                        userId,
                        workspaceId,
                        BuildCitations(partialResults, retrievalOptions.MaximumContextCharacters),
                        isGrounded: false,
                        resultCode: RetrievalUnavailableResult,
                        cancellationToken: cancellationToken);
                    throw;
                }
                catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    var partialResults = RankRefinedResults(
                        retrievalSets,
                        retrievalOptions.ReciprocalRankConstant,
                        MaximumCitations);
                    await RecordTraceAsync(
                        userId,
                        workspaceId,
                        BuildCitations(partialResults, retrievalOptions.MaximumContextCharacters),
                        isGrounded: false,
                        resultCode: RetrievalUnavailableResult,
                        cancellationToken: cancellationToken);
                    throw new IOException("The knowledge retrieval service timed out.", exception);
                }
            }
        }

        var hits = RankRefinedResults(
            retrievalSets,
            retrievalOptions.ReciprocalRankConstant,
            MaximumCitations);
        var citations = BuildCitations(hits, retrievalOptions.MaximumContextCharacters);
        if (citations.Count == 0)
        {
            return await RecordAnswerAsync(
                userId,
                workspaceId,
                InsufficientEvidenceAnswer,
                citations,
                isGrounded: false,
                resultCode: InsufficientEvidenceResult,
                cancellationToken: cancellationToken);
        }

        var knownCitationIds = citations
            .Select(citation => citation.CitationId)
            .ToHashSet(StringComparer.Ordinal);
        string? answer = null;
        string[] sentences = [];
        string? rejectedAnswer = null;
        // Small local models sometimes drop citations or answer as a bulleted list.
        // One corrective retry recovers most of those; the retry is held to exactly
        // the same citation and evidence checks, so it cannot weaken grounding.
        for (var attempt = 0; attempt < 2 && answer is null; attempt++)
        {
            string generatedAnswer;
            try
            {
                generatedAnswer = rejectedAnswer is null
                    ? await answerGenerator.GenerateAsync(
                        normalizedQuestion,
                        citations,
                        cancellationToken)
                    : await answerGenerator.RegenerateWithCitationsAsync(
                        normalizedQuestion,
                        citations,
                        rejectedAnswer,
                        cancellationToken);
            }
            catch (IOException)
            {
                await RecordTraceAsync(
                    userId,
                    workspaceId,
                    citations,
                    isGrounded: false,
                    resultCode: ModelUnavailableResult,
                    cancellationToken: cancellationToken);
                throw;
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                await RecordTraceAsync(
                    userId,
                    workspaceId,
                    citations,
                    isGrounded: false,
                    resultCode: ModelUnavailableResult,
                    cancellationToken: cancellationToken);
                throw new IOException("The knowledge answer model timed out.", exception);
            }

            if (string.Equals(
                    generatedAnswer.Trim(),
                    InsufficientEvidenceMarker,
                    StringComparison.OrdinalIgnoreCase))
            {
                return await RecordAnswerAsync(
                    userId,
                    workspaceId,
                    InsufficientEvidenceAnswer,
                    citations,
                    isGrounded: false,
                    resultCode: ModelInsufficientEvidenceResult,
                    cancellationToken: cancellationToken);
            }

            var candidate = CitationReferenceRegex().Replace(
                generatedAnswer.Trim(),
                match => knownCitationIds.Contains(match.Groups[1].Value)
                    ? match.Value
                    : string.Empty);
            candidate = CitationAfterTerminatorRegex().Replace(candidate, match =>
                $" {match.Groups[2].Value.Trim()}{match.Groups[1].Value}");
            candidate = WhitespaceBeforePunctuationRegex().Replace(candidate, "$1");
            var candidateSentences = SentenceBoundaryRegex()
                .Split(candidate)
                .Where(sentence => !string.IsNullOrWhiteSpace(sentence))
                .ToArray();
            if (candidateSentences.Length == 0 ||
                candidateSentences.Any(sentence =>
                    string.IsNullOrWhiteSpace(CitationReferenceRegex().Replace(sentence, string.Empty).Trim()) ||
                    !CitationReferenceRegex()
                        .Matches(sentence)
                        .Cast<Match>()
                        .Any(match => knownCitationIds.Contains(match.Groups[1].Value))))
            {
                rejectedAnswer = generatedAnswer.Trim();
                continue;
            }

            answer = candidate;
            sentences = candidateSentences;
        }

        if (answer is null)
        {
            return await RecordAnswerAsync(
                userId,
                workspaceId,
                UncitedAnswer,
                citations,
                isGrounded: false,
                resultCode: UngroundedResult,
                cancellationToken: cancellationToken);
        }

        var referencedCitationIds = sentences
            .SelectMany(sentence => CitationReferenceRegex()
                .Matches(sentence)
                .Cast<Match>()
                .Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var citedSet = referencedCitationIds.ToHashSet(StringComparer.Ordinal);
        var resolvedCitations = citations
            .Where(citation => citedSet.Contains(citation.CitationId))
            .ToArray();
        string? verifiedAnswer;
        try
        {
            verifiedAnswer = await answerGenerator.VerifyEvidenceAsync(
                normalizedQuestion,
                answer,
                resolvedCitations,
                cancellationToken)
                ? answer
                : await KeepVerifiedSentencesAsync(normalizedQuestion, sentences, citations, cancellationToken);
        }
        catch (IOException)
        {
            await RecordTraceAsync(
                userId,
                workspaceId,
                citations,
                isGrounded: false,
                resultCode: ModelUnavailableResult,
                cancellationToken: cancellationToken);
            throw;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            await RecordTraceAsync(
                userId,
                workspaceId,
                citations,
                isGrounded: false,
                resultCode: ModelUnavailableResult,
                cancellationToken: cancellationToken);
            throw new IOException("The evidence verification model timed out.", exception);
        }

        if (verifiedAnswer is null)
        {
            return await RecordAnswerAsync(
                userId,
                workspaceId,
                UnsupportedAnswer,
                citations,
                isGrounded: false,
                resultCode: UnsupportedClaimsResult,
                cancellationToken: cancellationToken);
        }

        var keptCitationIds = CitationReferenceRegex()
            .Matches(verifiedAnswer)
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        return await RecordAnswerAsync(
            userId,
            workspaceId,
            verifiedAnswer,
            citations,
            isGrounded: true,
            resultCode: GroundedResult,
            cancellationToken: cancellationToken,
            responseCitations: resolvedCitations
                .Where(citation => keptCitationIds.Contains(citation.CitationId))
                .ToArray());
    }

    /// <summary>
    /// When a multi-sentence answer fails verification as a whole, checks each sentence
    /// on its own and keeps only those its cited evidence supports, with a visible note
    /// that something was left out. Every sentence returned has passed verification.
    /// </summary>
    private async Task<string?> KeepVerifiedSentencesAsync(
        string question,
        IReadOnlyList<string> sentences,
        IReadOnlyList<KnowledgeCitationDto> citations,
        CancellationToken cancellationToken)
    {
        if (sentences.Count < 2)
        {
            return null;
        }

        var kept = new List<string>();
        foreach (var sentence in sentences)
        {
            var cited = CitationReferenceRegex()
                .Matches(sentence)
                .Select(match => match.Groups[1].Value)
                .ToHashSet(StringComparer.Ordinal);
            var sentenceCitations = citations
                .Where(citation => cited.Contains(citation.CitationId))
                .ToArray();
            if (await answerGenerator.VerifyEvidenceAsync(question, sentence.Trim(), sentenceCitations, cancellationToken))
            {
                kept.Add(sentence.Trim());
            }
        }

        return kept.Count == 0
            ? null
            : $"{string.Join(" ", kept)}\n\n{PartiallyVerifiedNote}";
    }

    public async Task<IReadOnlyList<KnowledgeRetrievalTraceDto>> ListRecentTracesAsync(
        Guid userId,
        Guid workspaceId,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaximumTracePageSize)
        {
            throw new KnowledgeValidationException(
                $"Trace limit must be between 1 and {MaximumTracePageSize}.");
        }

        var membership = await workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken);
        if (membership is null)
        {
            throw new UnauthorizedAccessException("You are not a member of this workspace.");
        }

        var traces = await traceRepository.ListRecentAsync(
            workspaceId,
            userId,
            limit,
            cancellationToken);
        return traces.Select(trace => new KnowledgeRetrievalTraceDto(
            trace.Id,
            trace.CreatedAtUtc,
            trace.IsGrounded,
            trace.ResultCode,
            trace.Citations
                .OrderBy(citation => citation.CitationId, StringComparer.Ordinal)
                .Select(citation => new KnowledgeRetrievalTraceCitationDto(
                    citation.CitationId,
                    citation.DocumentId,
                    citation.SourceType,
                    citation.SourceId,
                    citation.ChunkOrdinal))
                .ToArray()))
            .ToArray();
    }

    private async Task<KnowledgeAnswerDto> RecordAnswerAsync(
        Guid userId,
        Guid workspaceId,
        string answer,
        IReadOnlyList<KnowledgeCitationDto> traceCitations,
        bool isGrounded,
        string resultCode,
        CancellationToken cancellationToken,
        IReadOnlyList<KnowledgeCitationDto>? responseCitations = null)
    {
        var traceId = await RecordTraceAsync(
            userId,
            workspaceId,
            traceCitations,
            isGrounded,
            resultCode,
            cancellationToken);
        return new KnowledgeAnswerDto(
            traceId,
            answer,
            responseCitations ?? [],
            isGrounded);
    }

    private Task<Guid> RecordTraceAsync(
        Guid userId,
        Guid workspaceId,
        IReadOnlyList<KnowledgeCitationDto> citations,
        bool isGrounded,
        string resultCode,
        CancellationToken cancellationToken) =>
        traceRepository.RecordAsync(
            workspaceId,
            userId,
            isGrounded,
            resultCode,
            citations.Select(citation => new KnowledgeRetrievalTraceCitation
            {
                CitationId = citation.CitationId,
                DocumentId = citation.DocumentId,
                SourceType = citation.SourceType,
                SourceId = citation.SourceId,
                ChunkOrdinal = citation.ChunkOrdinal
            }).ToArray(),
            cancellationToken);

    private static IReadOnlyList<KnowledgeSearchHit> RankRefinedResults(
        IReadOnlyList<IReadOnlyList<KnowledgeSearchHit>> retrievalSets,
        int reciprocalRankConstant,
        int limit)
    {
        var ranked = new Dictionary<(Guid DocumentId, int ChunkOrdinal), (KnowledgeSearchHit Hit, double Score)>();
        foreach (var results in retrievalSets)
        {
            for (var index = 0; index < results.Count; index++)
            {
                var hit = results[index];
                var key = (hit.DocumentId, hit.ChunkOrdinal);
                var score = 1d / (reciprocalRankConstant + index + 1);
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

        return ranked.Values
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Hit.DocumentName, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(item => item.Hit)
            .ToArray();
    }

    private static IReadOnlyList<KnowledgeCitationDto> BuildCitations(
        IReadOnlyList<KnowledgeSearchHit> hits,
        int maximumCharacters)
    {
        var citations = new List<KnowledgeCitationDto>(Math.Min(hits.Count, MaximumCitations));
        var contextCharacters = 0;
        foreach (var hit in hits.Take(MaximumCitations))
        {
            var remainingCharacters = maximumCharacters - contextCharacters;
            if (remainingCharacters <= 0)
            {
                break;
            }

            var excerpt = hit.Excerpt.Length <= remainingCharacters
                ? hit.Excerpt
                : hit.Excerpt[..remainingCharacters];
            if (string.IsNullOrWhiteSpace(excerpt))
            {
                continue;
            }

            var citation = $"C{citations.Count + 1}";
            citations.Add(new KnowledgeCitationDto(
                citation,
                hit.DocumentId,
                hit.SourceType,
                hit.SourceId,
                hit.DocumentName,
                hit.ChunkOrdinal,
                excerpt,
                hit.SourceUri));
            contextCharacters += excerpt.Length;
        }

        return citations;
    }

    private async Task<IReadOnlyList<KnowledgeSearchHit>> SearchWithTelemetryAsync(
        Guid userId,
        Guid workspaceId,
        string query,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds)
    {
        var startedTimestamp = Stopwatch.GetTimestamp();
        var outcome = "error";
        try
        {
            var results = await knowledgeService.SearchAsync(
                userId,
                workspaceId,
                query,
                category: null,
                limit: MaximumCitations,
                cancellationToken: cancellationToken,
                sourceIds: sourceIds);
            outcome = "completed";
            return results;
        }
        finally
        {
            ToolMeshTelemetry.RecordKnowledgeSearch(
                outcome,
                Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds);
        }
    }

    [GeneratedRegex(@"\[(C\d+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex CitationReferenceRegex();

    [GeneratedRegex(@"(?<=[.!?])\s+|\r?\n+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundaryRegex();

    [GeneratedRegex(@"\s+([,.;:!?])", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceBeforePunctuationRegex();

    // Matches citations written after the sentence terminator ("...claim. [C1]")
    // so they can be moved back inside the sentence they support ("...claim [C1].").
    [GeneratedRegex(@"([.!?])((?:[ \t]*\[C\d+\])+)", RegexOptions.CultureInvariant)]
    private static partial Regex CitationAfterTerminatorRegex();
}
