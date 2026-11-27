namespace ToolMesh.Domain;

public sealed class KnowledgeSource
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public Guid? IntegrationConnectionId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string ProviderSourceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? SourceUri { get; set; }
    public KnowledgeSourceStatus Status { get; set; } = KnowledgeSourceStatus.Pending;
    public bool IsActive { get; set; } = true;
    public DateTime? LastSyncedAtUtc { get; set; }
    public DateTime? ProviderModifiedAtUtc { get; set; }
    public DateTime? NextSyncAtUtc { get; set; }
    public DateTime? SyncLeaseExpiresAtUtc { get; set; }
    public Guid? SyncLeaseId { get; set; }
    public int SyncFailureCount { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public IntegrationConnection? IntegrationConnection { get; set; }
    public Workspace Workspace { get; set; } = default!;
}
