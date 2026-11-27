namespace ToolMesh.Domain;

public sealed class AgentConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public Guid AgentProfileId { get; set; }
    public string Title { get; set; } = string.Empty;
    public Guid? ActiveExecutionId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
