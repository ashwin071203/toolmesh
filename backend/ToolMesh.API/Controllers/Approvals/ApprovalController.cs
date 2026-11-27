using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces/{workspaceId:guid}/approvals")]
public sealed class ApprovalController(IApprovalService approvalService) : ControllerBase
{
    [HttpGet("policies")]
    public async Task<ActionResult<IReadOnlyList<ApprovalPolicyDto>>> ListPolicies(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await approvalService.ListPoliciesAsync(
                CurrentUserId(),
                workspaceId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPut("policies")]
    public async Task<ActionResult<ApprovalPolicyDto>> SavePolicy(
        Guid workspaceId,
        [FromBody] SaveApprovalPolicyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await approvalService.SavePolicyAsync(
                CurrentUserId(),
                workspaceId,
                null,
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
    }

    [HttpPut("policies/{policyId:guid}")]
    public async Task<ActionResult<ApprovalPolicyDto>> UpdatePolicy(
        Guid workspaceId,
        Guid policyId,
        [FromBody] SaveApprovalPolicyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await approvalService.SavePolicyAsync(
                CurrentUserId(),
                workspaceId,
                policyId,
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
        catch (ApprovalNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }

    [HttpGet("requests")]
    public async Task<ActionResult<IReadOnlyList<ApprovalRequestDto>>> ListRequests(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await approvalService.ListRequestsAsync(
                CurrentUserId(),
                workspaceId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("requests")]
    public async Task<ActionResult<ApprovalRequestDto>> RequestApproval(
        Guid workspaceId,
        [FromBody] CreateApprovalRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await approvalService.RequestAsync(
                CurrentUserId(),
                workspaceId,
                request,
                cancellationToken);
            return StatusCode(StatusCodes.Status201Created, result);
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

    [HttpPost("requests/{requestId:guid}/decision")]
    public async Task<ActionResult<ApprovalRequestDto>> Decide(
        Guid workspaceId,
        Guid requestId,
        [FromBody] DecideApprovalRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await approvalService.DecideAsync(
                CurrentUserId(),
                workspaceId,
                requestId,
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
        catch (ApprovalConflictException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (ApprovalNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }

    [HttpPost("requests/{requestId:guid}/execute")]
    public async Task<ActionResult<ApprovalRequestDto>> Execute(
        Guid workspaceId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await approvalService.ExecuteAsync(
                CurrentUserId(),
                workspaceId,
                requestId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ApprovalConflictException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (ApprovalNotFoundException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    private Guid CurrentUserId() =>
        Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
}
