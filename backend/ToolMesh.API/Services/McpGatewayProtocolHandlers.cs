using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ToolMesh.API.Authentication;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Services;

public static class McpGatewayProtocolHandlers
{
    public static async ValueTask<ListToolsResult> ListToolsAsync(
        RequestContext<ListToolsRequestParams> request,
        CancellationToken cancellationToken)
    {
        var (clientId, workspaceId) = GetClientIdentity(request.User);
        var gateway = GetGateway(request.Services);
        var tools = await gateway.ListToolsForClientAsync(clientId, workspaceId, cancellationToken);
        return new ListToolsResult
        {
            Tools = tools.Select(tool =>
            {
                using var inputSchema = JsonDocument.Parse(tool.InputSchema);
                return new Tool
                {
                    Name = tool.ToolName,
                    Description = $"{tool.Description} Risk classification: read-only.",
                    InputSchema = inputSchema.RootElement.Clone(),
                };
            }).ToList(),
        };
    }

    public static async ValueTask<CallToolResult> CallToolAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken)
    {
        var (clientId, workspaceId) = GetClientIdentity(request.User);
        var arguments = (request.Params.Arguments ?? new Dictionary<string, JsonElement>())
            .ToDictionary(
                argument => argument.Key,
                argument => (object?)argument.Value,
                StringComparer.Ordinal);
        var gateway = GetGateway(request.Services);
        try
        {
            var result = await gateway.InvokeToolForClientAsync(
                clientId,
                workspaceId,
                request.Params.Name,
                arguments,
                cancellationToken);

            return new CallToolResult
            {
                IsError = result.Success ? null : true,
                Content = [new TextContentBlock { Text = result.Result }],
            };
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or
                InvalidOperationException or
                KeyNotFoundException or
                McpRemoteServerException)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = exception.Message }],
            };
        }
    }

    private static IMcpGatewayService GetGateway(IServiceProvider? services) =>
        services?.GetRequiredService<IMcpGatewayService>()
            ?? throw new InvalidOperationException("The MCP request service provider is unavailable.");

    private static (Guid ClientId, Guid WorkspaceId) GetClientIdentity(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var clientId) ||
            !Guid.TryParse(
                user.FindFirst(McpClientAuthenticationDefaults.WorkspaceIdClaim)?.Value,
                out var workspaceId))
        {
            throw new UnauthorizedAccessException("An authenticated MCP client is required.");
        }

        var scopes = user.FindAll(McpClientAuthenticationDefaults.ScopeClaim)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.Ordinal);
        if (!scopes.Contains(McpClientAuthenticationDefaults.WorkspaceReadScope) ||
            !scopes.Contains(McpClientAuthenticationDefaults.ToolInvokeScope))
        {
            throw new UnauthorizedAccessException("The MCP client is missing required gateway scopes.");
        }

        return (clientId, workspaceId);
    }
}
