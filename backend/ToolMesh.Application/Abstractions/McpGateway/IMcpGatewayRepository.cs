namespace ToolMesh.Application.Interfaces;

using ToolMesh.Domain;

public interface IMcpGatewayRepository
{
    Task<McpServer?> GetServerByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<McpServer?> GetServerByNameAsync(Guid workspaceId, string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpServer>> ListServersAsync(Guid workspaceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpServer>> ListEnabledServersAsync(CancellationToken cancellationToken);
    Task AddServerAsync(McpServer server, CancellationToken cancellationToken);
    Task UpdateServerAsync(McpServer server, CancellationToken cancellationToken);

    Task<McpClient?> GetClientByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<McpClient?> GetClientByClientIdAsync(Guid workspaceId, string clientId, CancellationToken cancellationToken);
    Task<McpClient?> GetClientByClientIdAsync(string clientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpClient>> ListClientsAsync(Guid workspaceId, CancellationToken cancellationToken);
    Task AddClientAsync(McpClient client, CancellationToken cancellationToken);
    Task UpdateClientAsync(McpClient client, CancellationToken cancellationToken);
    Task AddClientCredentialAsync(McpClientCredential credential, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpClientCredential>> GetClientCredentialsAsync(Guid clientId, CancellationToken cancellationToken);

    Task<McpTool?> GetToolByNameAsync(Guid workspaceId, string toolName, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpTool>> ListToolsAsync(Guid workspaceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<McpInvocation>> ListInvocationsAsync(
        Guid workspaceId,
        int skip,
        int take,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<McpDiscoveryRun>> ListDiscoveryRunsAsync(
        Guid workspaceId,
        int skip,
        int take,
        CancellationToken cancellationToken);
    Task AddDiscoveryRunAsync(McpDiscoveryRun run, CancellationToken cancellationToken);
    Task AddInvocationAsync(McpInvocation invocation, CancellationToken cancellationToken);
    Task AddToolAsync(McpTool tool, CancellationToken cancellationToken);
    Task UpdateToolAsync(McpTool tool, CancellationToken cancellationToken);
}
