using ToolMesh.Domain;

namespace ToolMesh.Application;

public sealed record KnowledgeDocumentDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string Category,
    int VersionNumber,
    bool IsCurrent,
    bool IsPrivate,
    string ContentType,
    long SizeBytes,
    string Status,
    string? ProcessingError,
    DateTime CreatedAt,
    DateTime? IndexedAt,
    string? SourceUri);

public static class KnowledgeDocumentMapping
{
    public static KnowledgeDocumentDto ToDto(this KnowledgeDocument document) =>
        new(
            document.Id,
            document.WorkspaceId,
            document.Name,
            document.Category,
            document.VersionNumber,
            document.IsCurrent,
            document.IsPrivate,
            document.ContentType,
            document.SizeBytes,
            document.Status.ToString(),
            document.ProcessingError,
            document.CreatedAt,
            document.IndexedAt,
            document.SourceUri);
}
