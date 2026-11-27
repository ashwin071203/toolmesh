using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Agents;

public sealed class AgentMcpToolExecutor(
    IMcpGatewayService gatewayService,
    IMcpGatewayRepository gatewayRepository,
    IWorkspaceRepository workspaceRepository) : IAgentToolExecutor
{
    private const string AgentScopes = "workspace:read,tool:invoke";

    public async Task<IReadOnlyList<AgentToolDescription>> ListAuthorizedToolsAsync(
        Guid userId,
        Guid workspaceId,
        AgentProfile profile,
        CancellationToken cancellationToken)
    {
        await EnsureProfileAccessAsync(userId, workspaceId, profile, cancellationToken);
        var allowedNames = ReadAllowedToolNames(profile);
        if (allowedNames.Count == 0)
        {
            return [];
        }

        var tools = await gatewayService.ListToolsAsync(userId, workspaceId, cancellationToken);
        return tools
            .Where(tool =>
                allowedNames.Contains(tool.ToolName) &&
                tool.Enabled &&
                string.Equals(tool.RiskLevel, nameof(McpToolRiskLevel.ReadOnly), StringComparison.OrdinalIgnoreCase))
            .Select(tool => new AgentToolDescription(
                tool.ToolName,
                tool.Description,
                tool.InputSchema))
            .ToArray();
    }

    public async Task<AgentToolResult> InvokeReadOnlyAsync(
        Guid userId,
        Guid workspaceId,
        AgentProfile profile,
        string toolName,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        await EnsureProfileAccessAsync(userId, workspaceId, profile, cancellationToken);
        if (!ReadAllowedToolNames(profile).Contains(toolName))
        {
            throw new UnauthorizedAccessException("The selected MCP tool is not allowed by this agent profile.");
        }

        var client = await GetOrCreateInternalClientAsync(
            userId,
            workspaceId,
            profile,
            cancellationToken);
        var result = await gatewayService.InvokeToolForClientAsync(
            client.Id,
            workspaceId,
            toolName,
            arguments,
            cancellationToken);
        if (!result.Success)
        {
            throw new IOException($"MCP tool '{toolName}' failed.");
        }

        return new AgentToolResult(result.ToolName, result.Result);
    }

    private async Task EnsureProfileAccessAsync(
        Guid userId,
        Guid workspaceId,
        AgentProfile profile,
        CancellationToken cancellationToken)
    {
        if (profile.WorkspaceId != workspaceId ||
            await workspaceRepository.GetMembershipAsync(
                workspaceId,
                userId,
                cancellationToken) is null)
        {
            throw new UnauthorizedAccessException("The agent profile is not available in this workspace.");
        }
    }

    private async Task<McpClient> GetOrCreateInternalClientAsync(
        Guid userId,
        Guid workspaceId,
        AgentProfile profile,
        CancellationToken cancellationToken)
    {
        var clientId = $"agent-{profile.Id:N}";
        var client = await gatewayRepository.GetClientByClientIdAsync(
            workspaceId,
            clientId,
            cancellationToken);
        if (client is not null)
        {
            return client;
        }

        client = new McpClient
        {
            WorkspaceId = workspaceId,
            CreatedByUserId = profile.CreatedByUserId == Guid.Empty
                ? userId
                : profile.CreatedByUserId,
            Name = $"Agent: {profile.Name}",
            ClientId = clientId,
            DisplayName = profile.Name,
            AllowedScopes = AgentScopes,
            Status = McpClientStatus.Active,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        try
        {
            await gatewayRepository.AddClientAsync(client, cancellationToken);
            return client;
        }
        catch (DbUpdateException)
        {
            client = await gatewayRepository.GetClientByClientIdAsync(
                workspaceId,
                clientId,
                cancellationToken);
            if (client is not null)
            {
                return client;
            }

            throw;
        }
    }

    private static HashSet<string> ReadAllowedToolNames(AgentProfile profile)
    {
        try
        {
            return (JsonSerializer.Deserialize<string[]>(profile.AllowedToolNamesJson) ?? [])
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"Agent profile '{profile.Id}' has invalid allowed-tool configuration.",
                exception);
        }
    }
}
