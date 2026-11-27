namespace ToolMesh.Application;

public sealed record KnowledgeCitationDto(
    string CitationId,
    Guid DocumentId,
    string SourceType,
    string SourceId,
    string DocumentName,
    int ChunkOrdinal,
    string Excerpt,
    string? SourceUri);

public sealed record KnowledgeAnswerDto(
    Guid TraceId,
    string Answer,
    IReadOnlyList<KnowledgeCitationDto> Citations,
    bool IsGrounded);

public sealed record KnowledgeRetrievalTraceDto(
    Guid Id,
    DateTime CreatedAtUtc,
    bool IsGrounded,
    string ResultCode,
    IReadOnlyList<KnowledgeRetrievalTraceCitationDto> Citations);

public sealed record KnowledgeRetrievalTraceCitationDto(
    string CitationId,
    Guid DocumentId,
    string SourceType,
    string SourceId,
    int ChunkOrdinal);
