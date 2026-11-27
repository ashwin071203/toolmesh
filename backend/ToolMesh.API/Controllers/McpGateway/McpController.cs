using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/mcp")]
public sealed class McpController : ControllerBase
{
    private readonly IMcpGatewayService _gatewayService;

    public McpController(IMcpGatewayService gatewayService)
    {
        _gatewayService = gatewayService;
    }

    [HttpGet("workspaces/{workspaceId:guid}/servers")]
    public async Task<ActionResult<IReadOnlyList<McpServerDto>>> ListServers(Guid workspaceId, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var servers = await _gatewayService.ListServersAsync(userId, workspaceId, cancellationToken);
        return Ok(servers);
    }

    [HttpPost("workspaces/{workspaceId:guid}/servers")]
    public async Task<ActionResult<McpServerDto>> RegisterServer(Guid workspaceId, [FromBody] RegisterMcpServerRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var userId = GetUserId();
            var server = await _gatewayService.RegisterServerAsync(userId, workspaceId, request, cancellationToken);
            return Ok(server);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpPost("workspaces/{workspaceId:guid}/servers/{serverId:guid}/discover")]
    public async Task<ActionResult<McpServerDto>> DiscoverServer(
        Guid workspaceId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _gatewayService.DiscoverServerAsync(
                GetUserId(),
                workspaceId,
                serverId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpPost("workspaces/{workspaceId:guid}/servers/{serverId:guid}/disconnect")]
    public async Task<ActionResult<McpServerDto>> DisconnectServer(
        Guid workspaceId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _gatewayService.DisconnectServerAsync(
                GetUserId(),
                workspaceId,
                serverId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }

    [HttpPut("workspaces/{workspaceId:guid}/tools/{toolId:guid}/policy")]
    public async Task<ActionResult<McpToolDto>> UpdateToolPolicy(
        Guid workspaceId,
        Guid toolId,
        [FromBody] UpdateMcpToolPolicyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _gatewayService.UpdateToolPolicyAsync(
                GetUserId(),
                workspaceId,
                toolId,
                request,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpGet("workspaces/{workspaceId:guid}/clients")]
    public async Task<ActionResult<IReadOnlyList<McpClientDto>>> ListClients(Guid workspaceId, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var clients = await _gatewayService.ListClientsAsync(userId, workspaceId, cancellationToken);
        return Ok(clients);
    }

    [HttpPost("workspaces/{workspaceId:guid}/clients")]
    public async Task<ActionResult<McpClientRegistrationResult>> RegisterClient(Guid workspaceId, [FromBody] RegisterMcpClientRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var client = await _gatewayService.RegisterClientAsync(GetUserId(), workspaceId, request, cancellationToken);
            return Ok(client);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpPost("workspaces/{workspaceId:guid}/clients/{clientId}/credentials/rotate")]
    public async Task<ActionResult<McpClientCredentialResult>> RotateClientCredential(
        Guid workspaceId,
        string clientId,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _gatewayService.RotateClientCredentialAsync(
                GetUserId(),
                workspaceId,
                clientId,
                cancellationToken);
            return Ok(result);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpDelete("workspaces/{workspaceId:guid}/clients/{clientId}")]
    public async Task<IActionResult> RevokeClient(
        Guid workspaceId,
        string clientId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _gatewayService.RevokeClientAsync(
                GetUserId(),
                workspaceId,
                clientId,
                cancellationToken);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpGet("workspaces/{workspaceId:guid}/tools")]
    public async Task<ActionResult<IReadOnlyList<McpToolDto>>> ListTools(Guid workspaceId, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var tools = await _gatewayService.ListToolsAsync(userId, workspaceId, cancellationToken);
        return Ok(tools);
    }

    [HttpGet("workspaces/{workspaceId:guid}/invocations")]
    public async Task<ActionResult<IReadOnlyList<McpInvocationDto>>> ListInvocations(
        Guid workspaceId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var history = await _gatewayService.ListInvocationHistoryAsync(
                GetUserId(),
                workspaceId,
                page,
                pageSize,
                cancellationToken);
            return Ok(history);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpGet("workspaces/{workspaceId:guid}/discovery-runs")]
    public async Task<ActionResult<IReadOnlyList<McpDiscoveryRunDto>>> ListDiscoveryRuns(
        Guid workspaceId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var history = await _gatewayService.ListDiscoveryHistoryAsync(
                GetUserId(),
                workspaceId,
                page,
                pageSize,
                cancellationToken);
            return Ok(history);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpPost("workspaces/{workspaceId:guid}/clients/{clientId}/tools/{toolName}/invoke")]
    public async Task<ActionResult<InvokeMcpToolResult>> InvokeTool(
        Guid workspaceId,
        string clientId,
        string toolName,
        [FromBody] InvokeMcpToolRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var userId = GetUserId();
            var result = await _gatewayService.InvokeToolAsync(
                userId,
                workspaceId,
                clientId,
                request.ClientSecret,
                toolName,
                request.Arguments ?? new Dictionary<string, object?>(),
                cancellationToken);

            return Ok(result);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private Guid GetUserId()
    {
        var claim = User.FindFirst("sub") ?? User.FindFirst(ClaimTypes.NameIdentifier);
        return claim is not null && Guid.TryParse(claim.Value, out var userId)
            ? userId
            : throw new InvalidOperationException("User is not authenticated.");
    }
}
