using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/invitations")]
public sealed class InvitationController : ControllerBase
{
    private readonly IWorkspaceService _workspaceService;

    public InvitationController(IWorkspaceService workspaceService)
    {
        _workspaceService = workspaceService;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<WorkspaceInvitationDto>>> List(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var invitations = await _workspaceService.GetPendingInvitationsAsync(userId, cancellationToken);
        return Ok(invitations);
    }

    [HttpPost("{invitationId:guid}/accept")]
    public async Task<IActionResult> Accept(Guid invitationId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        await _workspaceService.AcceptInvitationAsync(userId, invitationId, cancellationToken);
        return NoContent();
    }

    [HttpPost("{invitationId:guid}/reject")]
    public async Task<IActionResult> Reject(Guid invitationId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        await _workspaceService.RejectInvitationAsync(userId, invitationId, cancellationToken);
        return NoContent();
    }
}
