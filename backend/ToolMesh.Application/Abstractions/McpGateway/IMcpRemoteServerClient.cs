namespace ToolMesh.Application.Interfaces;

using ToolMesh.Application;

public interface IMcpRemoteServerClient
{
    Task<IReadOnlyList<McpRemoteToolDefinition>> DiscoverToolsAsync(
        string baseUrl,
        string transportType,
        string? bearerToken,
        CancellationToken cancellationToken);

    Task<McpRemoteToolResult> InvokeToolAsync(
        string baseUrl,
        string transportType,
        string? bearerToken,
        string toolName,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken);
}
