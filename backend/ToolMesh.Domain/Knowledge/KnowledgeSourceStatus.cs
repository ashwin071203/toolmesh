namespace ToolMesh.Domain;

public enum KnowledgeSourceStatus
{
    Pending = 0,
    Syncing = 1,
    Connected = 2,
    Error = 3,
    NeedsReauthorization = 4,
    Revoked = 5,
}
