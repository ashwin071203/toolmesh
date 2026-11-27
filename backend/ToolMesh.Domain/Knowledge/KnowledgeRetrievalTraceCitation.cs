namespace ToolMesh.Domain;

public sealed class KnowledgeRetrievalTraceCitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TraceId { get; set; }
    public string CitationId { get; set; } = string.Empty;
    public Guid DocumentId { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public string SourceId { get; set; } = string.Empty;
    public int ChunkOrdinal { get; set; }
}
