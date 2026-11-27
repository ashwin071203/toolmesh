using ToolMesh.Domain;

namespace ToolMesh.Application;

public sealed record KnowledgeSourceDto(
    Guid Id,
    Guid WorkspaceId,
    string Provider,
    string ProviderSourceId,
    string Name,
    string? SourceUri,
    string Status,
    bool IsActive,
    DateTime? LastSyncedAtUtc,
    string? LastError,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public static class KnowledgeSourceMapping
{
    public static KnowledgeSourceDto ToDto(this KnowledgeSource source) =>
        new(
            source.Id,
            source.WorkspaceId,
            source.Provider,
            source.ProviderSourceId,
            source.Name,
            source.SourceUri,
            source.Status.ToString(),
            source.IsActive,
            source.LastSyncedAtUtc,
            source.LastError,
            source.CreatedAt,
            source.UpdatedAt);
}
