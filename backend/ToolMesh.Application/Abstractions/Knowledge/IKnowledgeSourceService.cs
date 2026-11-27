using ToolMesh.Application;
using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IKnowledgeSourceService
{
    Task<IReadOnlyList<KnowledgeSourceDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<KnowledgeSourceDto> RegisterNotionPageAsync(
        Guid userId,
        Guid workspaceId,
        string pageId,
        CancellationToken cancellationToken);

    Task<KnowledgeSourceDto> RegisterSourceAsync(
        Guid userId,
        Guid workspaceId,
        string provider,
        string providerSourceId,
        CancellationToken cancellationToken);

    Task<KnowledgeSourceDto> RequestSyncAsync(
        Guid userId,
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken);

    Task<bool> ProcessNextAsync(CancellationToken cancellationToken);
}

public interface IKnowledgeSourceConnector
{
    string Provider { get; }

    Task<KnowledgeSourceContent> ReadAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken);

    /// <summary>
    /// True when the identifier a person can find in the provider's UI differs from the
    /// provider API identifier, so registration must resolve it with the provider first.
    /// </summary>
    bool ResolvesSourceIdOnRegistration => false;

    /// <summary>
    /// Turns user-entered input into the canonical provider API identifier that
    /// <see cref="ReadAsync"/> returns as its record ID. Throws
    /// <c>KnowledgeValidationException</c> with guidance when the input cannot be resolved.
    /// </summary>
    Task<string> ResolveSourceIdAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken) =>
        Task.FromResult(providerSourceId);
}

public interface IKnowledgeSourceDocumentService
{
    Task<KnowledgeDocumentDto> UploadSourceDocumentAsync(
        Guid userId,
        Guid workspaceId,
        Guid sourceId,
        string sourceRecordId,
        string sourceUri,
        DateTime? providerModifiedAtUtc,
        string fileName,
        Stream content,
        CancellationToken cancellationToken);
}

public sealed record KnowledgeSourceContent(
    string RecordId,
    string Name,
    string SourceUri,
    DateTime? ProviderModifiedAtUtc,
    string Text);
