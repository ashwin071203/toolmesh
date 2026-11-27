using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces")]
public sealed class WorkspaceController : ControllerBase
{
    private readonly IWorkspaceService _workspaceService;

    public WorkspaceController(IWorkspaceService workspaceService)
    {
        _workspaceService = workspaceService;
    }

    [HttpPost]
    public async Task<ActionResult<WorkspaceSummaryDto>> Create([FromBody] CreateWorkspaceRequest request, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var workspace = await _workspaceService.CreateWorkspaceAsync(userId, request, cancellationToken);
        return Ok(workspace);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<WorkspaceSummaryDto>>> List(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var workspaces = await _workspaceService.GetWorkspacesAsync(userId, cancellationToken);
        return Ok(workspaces);
    }

    [HttpGet("{workspaceId:guid}")]
    public async Task<ActionResult<WorkspaceDetailDto>> Get(Guid workspaceId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var workspace = await _workspaceService.GetWorkspaceAsync(userId, workspaceId, cancellationToken);
        return Ok(workspace);
    }

    [HttpPut("{workspaceId:guid}")]
    public async Task<ActionResult<WorkspaceSummaryDto>> Update(
        Guid workspaceId,
        [FromBody] UpdateWorkspaceRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        try
        {
            return Ok(await _workspaceService.UpdateWorkspaceAsync(
                userId,
                workspaceId,
                request,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }

    [HttpPost("{workspaceId:guid}/ownership")]
    public async Task<ActionResult<WorkspaceSummaryDto>> TransferOwnership(
        Guid workspaceId,
        [FromBody] TransferWorkspaceOwnershipRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        try
        {
            return Ok(await _workspaceService.TransferOwnershipAsync(
                userId,
                workspaceId,
                request.NewOwnerUserId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    [HttpGet("{workspaceId:guid}/members")]
    public async Task<ActionResult<IReadOnlyList<WorkspaceMemberDto>>> Members(Guid workspaceId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var members = await _workspaceService.GetMembersAsync(userId, workspaceId, cancellationToken);
        return Ok(members);
    }

    [HttpPost("{workspaceId:guid}/invitations")]
    public async Task<ActionResult<WorkspaceInvitationDto>> Invite(Guid workspaceId, [FromBody] InviteMemberRequest request, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var invitation = await _workspaceService.InviteMemberAsync(userId, workspaceId, request, cancellationToken);
        return Ok(invitation);
    }

    [HttpPut("{workspaceId:guid}/members/{memberUserId:guid}/role")]
    public async Task<ActionResult<WorkspaceMemberDto>> UpdateRole(Guid workspaceId, Guid memberUserId, [FromBody] UpdateMemberRoleRequest request, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var updated = await _workspaceService.UpdateMemberRoleAsync(userId, workspaceId, memberUserId, request, cancellationToken);
        return Ok(updated);
    }

    [HttpDelete("{workspaceId:guid}/members/{memberUserId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid workspaceId, Guid memberUserId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        await _workspaceService.RemoveMemberAsync(userId, workspaceId, memberUserId, cancellationToken);
        return NoContent();
    }

    private Guid CurrentUserId() =>
        Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
}
