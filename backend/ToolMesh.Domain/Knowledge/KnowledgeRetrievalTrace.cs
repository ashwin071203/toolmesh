namespace ToolMesh.Domain;

public sealed class KnowledgeRetrievalTrace
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsGrounded { get; set; }
    public string ResultCode { get; set; } = string.Empty;
    public ICollection<KnowledgeRetrievalTraceCitation> Citations { get; set; } =
        new List<KnowledgeRetrievalTraceCitation>();
}
