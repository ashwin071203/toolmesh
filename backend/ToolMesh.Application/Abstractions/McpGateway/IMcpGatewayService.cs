namespace ToolMesh.Application.Interfaces;

using ToolMesh.Application;

public interface IMcpGatewayService
{
    Task<McpServerDto> RegisterServerAsync(Guid userId, Guid workspaceId, RegisterMcpServerRequest request, CancellationToken cancellationToken);
    Task<McpServerDto> DiscoverServerAsync(
        Guid userId,
        Guid workspaceId,
        Guid serverId,
        CancellationToken cancellationToken);
    Task<McpServerDto> DisconnectServerAsync(
        Guid userId,
        Guid workspaceId,
        Guid serverId,
        CancellationToken cancellationToken);
    Task CheckEnabledServersAsync(CancellationToken cancellationToken);
    Task<McpToolDto> UpdateToolPolicyAsync(
        Guid userId,
        Guid workspaceId,
        Guid toolId,
        UpdateMcpToolPolicyRequest request,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<McpServerDto>> ListServersAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken);
    Task<McpClientRegistrationResult> RegisterClientAsync(Guid userId, Guid workspaceId, RegisterMcpClientRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpClientDto>> ListClientsAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken);
    Task<McpClientCredentialResult> RotateClientCredentialAsync(Guid userId, Guid workspaceId, string clientId, CancellationToken cancellationToken);
    Task RevokeClientAsync(Guid userId, Guid workspaceId, string clientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpToolDto>> ListToolsAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpToolDto>> ListToolsForClientAsync(
        Guid clientId,
        Guid workspaceId,
        CancellationToken cancellationToken);
    Task<InvokeMcpToolResult> InvokeToolForClientAsync(
        Guid clientId,
        Guid workspaceId,
        string toolName,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<McpInvocationDto>> ListInvocationHistoryAsync(
        Guid userId,
        Guid workspaceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<McpDiscoveryRunDto>> ListDiscoveryHistoryAsync(
        Guid userId,
        Guid workspaceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<InvokeMcpToolResult> InvokeToolAsync(Guid userId, Guid workspaceId, string clientId, string clientSecret, string toolName, Dictionary<string, object?> arguments, CancellationToken cancellationToken);
}
