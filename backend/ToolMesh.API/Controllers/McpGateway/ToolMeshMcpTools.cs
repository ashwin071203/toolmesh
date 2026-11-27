using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json;
using ModelContextProtocol.Server;
using ToolMesh.API.Authentication;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[McpServerToolType]
public sealed class ToolMeshMcpTools
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IWorkspaceRepository _workspaceRepository;

    public ToolMeshMcpTools(
        IHttpContextAccessor httpContextAccessor,
        IWorkspaceRepository workspaceRepository)
    {
        _httpContextAccessor = httpContextAccessor;
        _workspaceRepository = workspaceRepository;
    }

    [McpServerTool, Description("Returns a read-only summary for the authenticated MCP client's authorized workspace.")]
    public async Task<string> GetWorkspaceSummary(string workspaceId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(workspaceId, out var parsedWorkspaceId))
        {
            throw new InvalidOperationException("A valid workspace ID is required.");
        }

        var user = _httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException("An authenticated ToolMesh principal is required.");
        }

        var mcpIdentity = user.Identities.FirstOrDefault(identity =>
            identity.IsAuthenticated &&
            string.Equals(identity.AuthenticationType, McpClientAuthenticationDefaults.Scheme, StringComparison.Ordinal));
        Guid? userId = null;
        if (mcpIdentity is not null)
        {
            var clientId = user.FindFirst(McpClientAuthenticationDefaults.ClientIdClaim)?.Value;
            var clientWorkspaceId = user.FindFirst(McpClientAuthenticationDefaults.WorkspaceIdClaim)?.Value;
            var scopes = user.FindAll(McpClientAuthenticationDefaults.ScopeClaim)
                .Select(claim => claim.Value)
                .ToHashSet(StringComparer.Ordinal);

            if (string.IsNullOrWhiteSpace(clientId) ||
                !Guid.TryParse(clientWorkspaceId, out var associatedWorkspaceId) ||
                associatedWorkspaceId != parsedWorkspaceId ||
                !scopes.Contains(McpClientAuthenticationDefaults.WorkspaceReadScope) ||
                !scopes.Contains(McpClientAuthenticationDefaults.ToolInvokeScope))
            {
                throw new UnauthorizedAccessException("The MCP client is not authorized to read this workspace.");
            }
        }
        else
        {
            var userIdClaim = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var parsedUserId))
            {
                throw new UnauthorizedAccessException("An authenticated ToolMesh user is required.");
            }

            userId = parsedUserId;
        }

        var workspace = await _workspaceRepository.GetByIdAsync(parsedWorkspaceId, cancellationToken);
        if (workspace is null)
        {
            throw new UnauthorizedAccessException("The user is not authorized to read this workspace.");
        }

        if (userId.HasValue)
        {
            var isWorkspaceOwner = workspace.OwnerId == userId.Value;
            var membership = isWorkspaceOwner
                ? null
                : await _workspaceRepository.GetMembershipAsync(parsedWorkspaceId, userId.Value, cancellationToken);

            if (!isWorkspaceOwner && membership is null)
            {
                throw new UnauthorizedAccessException("The user is not authorized to read this workspace.");
            }
        }

        return JsonSerializer.Serialize(new
        {
            workspaceId = workspace.Id,
            name = workspace.Name,
            status = "authorized",
            risk = "read-only",
        });
    }
}
