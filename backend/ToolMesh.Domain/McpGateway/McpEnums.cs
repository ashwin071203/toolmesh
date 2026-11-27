namespace ToolMesh.Domain.Enums;

public enum McpServerStatus
{
    Offline = 0,
    Connecting = 1,
    Healthy = 2,
    Degraded = 3,
}

public enum McpClientStatus
{
    Active = 0,
    Revoked = 1,
    Suspended = 2,
}

public enum McpToolRiskLevel
{
    ReadOnly = 0,
    LowRiskWrite = 1,
    SensitiveWrite = 2,
    Destructive = 3,
}
