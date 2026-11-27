using ToolMesh.Application;

namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeService
{
    Task<KnowledgeDocumentDto> UploadAsync(
        Guid userId,
        Guid workspaceId,
        string fileName,
        string contentType,
        string category,
        bool isPrivate,
        Stream content,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        string? category,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
        Guid userId,
        Guid workspaceId,
        string query,
        string? category,
        int limit,
        CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? sourceIds = null);

    Task ReindexAsync(
        Guid userId,
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken);
}

public interface IKnowledgeIngestionService
{
    Task<bool> ProcessNextAsync(CancellationToken cancellationToken);
}
