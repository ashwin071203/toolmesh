namespace ToolMesh.Application;

public sealed record RegisterMcpServerRequest(
    string Name,
    string BaseUrl,
    string TransportType,
    string? AuthType,
    string? Description,
    string? BearerToken = null);

public sealed record McpServerDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string BaseUrl,
    string TransportType,
    string AuthType,
    bool IsEnabled,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? LastHeartbeatAt,
    string? LastError);

public sealed record UpdateMcpToolPolicyRequest(bool Enabled, string RiskLevel);

public sealed record RegisterMcpClientRequest(
    string Name,
    string? DisplayName,
    string? AllowedScopes);

public sealed record McpClientDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string ClientId,
    string? DisplayName,
    string AllowedScopes,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record McpClientRegistrationResult(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string ClientId,
    string Secret,
    string? DisplayName,
    string AllowedScopes,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record McpClientCredentialResult(
    string ClientId,
    string Secret,
    DateTime CreatedAt,
    DateTime ExpiresAt);

public sealed record McpToolDto(
    Guid Id,
    Guid WorkspaceId,
    Guid ServerId,
    string Provider,
    string ToolName,
    string Description,
    string InputSchema,
    string OutputSchema,
    string RequiredPermissions,
    string RiskLevel,
    bool Enabled,
    DateTime DiscoveredAt,
    string Version,
    string HandlerReference);

public sealed record InvokeMcpToolRequest(
    string ClientSecret,
    Dictionary<string, object?>? Arguments);

public sealed record InvokeMcpToolResult(
    string ToolName,
    string Result,
    string RiskLevel,
    bool Success,
    DateTime InvokedAt);

public sealed record McpInvocationDto(
    Guid Id,
    Guid WorkspaceId,
    Guid ClientId,
    string ToolName,
    string RiskLevel,
    bool Succeeded,
    string? ResultSummary,
    string? ErrorMessage,
    DateTime StartedAtUtc,
    DateTime CompletedAtUtc,
    int DurationMilliseconds);

public sealed record McpDiscoveryRunDto(
    Guid Id,
    Guid WorkspaceId,
    Guid ServerId,
    bool Succeeded,
    int DiscoveredToolCount,
    string? ErrorMessage,
    DateTime StartedAtUtc,
    DateTime CompletedAtUtc);

public sealed record McpRemoteToolDefinition(
    string Name,
    string Description,
    string InputSchema,
    string? OutputSchema);

public sealed record McpRemoteToolResult(string Content, bool IsError);

public sealed class McpRemoteServerException(string message, Exception? innerException = null)
    : Exception(message, innerException);
