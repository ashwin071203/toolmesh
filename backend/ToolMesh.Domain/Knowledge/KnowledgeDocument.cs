namespace ToolMesh.Domain;

public sealed class KnowledgeDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid UploadedByUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public int VersionNumber { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public bool IsPrivate { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public string ObjectKey { get; set; } = string.Empty;
    public Guid? SourceId { get; set; }
    public string? SourceRecordId { get; set; }
    public string? SourceUri { get; set; }
    public DateTime? ProviderModifiedAtUtc { get; set; }
    public KnowledgeDocumentStatus Status { get; set; } = KnowledgeDocumentStatus.Pending;
    public string? ProcessingError { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? IndexedAt { get; set; }

    public KnowledgeSource? Source { get; set; }
}
