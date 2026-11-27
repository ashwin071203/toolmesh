namespace ToolMesh.Domain;

public sealed class AgentProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkspaceId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Instructions { get; set; } = string.Empty;
    public string ModelProvider { get; set; } = "ollama";
    public string ModelName { get; set; } = string.Empty;
    public string AllowedToolNamesJson { get; set; } = "[]";
    public string? AllowedKnowledgeSourceIdsJson { get; set; }
    public double Temperature { get; set; } = 0.2;
    public int MaximumTokens { get; set; } = 2048;
    public int MaximumToolCalls { get; set; } = 5;
    public int MaximumIterations { get; set; } = 5;
    public int ExecutionTimeoutSeconds { get; set; } = 120;
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
