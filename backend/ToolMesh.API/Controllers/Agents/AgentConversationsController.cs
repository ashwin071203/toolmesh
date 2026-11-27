using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces/{workspaceId:guid}/agent-conversations")]
public sealed class AgentConversationsController(
    IAgentConversationService conversationService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AgentConversationSummaryDto>>> List(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await conversationService.ListAsync(
                CurrentUserId(),
                workspaceId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<AgentConversationDetailDto>> Create(
        Guid workspaceId,
        [FromBody] CreateAgentConversationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var detail = await conversationService.CreateAsync(
                CurrentUserId(),
                workspaceId,
                request,
                cancellationToken);
            return CreatedAtAction(
                nameof(Get),
                new { workspaceId, conversationId = detail.Conversation.Id },
                detail);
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

    [HttpGet("{conversationId:guid}")]
    public async Task<ActionResult<AgentConversationDetailDto>> Get(
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await conversationService.GetAsync(
                CurrentUserId(),
                workspaceId,
                conversationId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
    }

    [HttpPost("{conversationId:guid}/messages")]
    public async Task<ActionResult<AgentConversationDetailDto>> Send(
        Guid workspaceId,
        Guid conversationId,
        [FromBody] SendAgentMessageRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await conversationService.SendAsync(
                CurrentUserId(),
                workspaceId,
                conversationId,
                request.Content,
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
        catch (AgentExecutionConflictException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (IOException)
        {
            return Problem(
                "The agent execution service is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpPost("{conversationId:guid}/executions/{executionId:guid}/resume")]
    public async Task<ActionResult<AgentConversationDetailDto>> Resume(
        Guid workspaceId,
        Guid conversationId,
        Guid executionId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await conversationService.ResumeAsync(
                CurrentUserId(),
                workspaceId,
                conversationId,
                executionId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (AgentExecutionConflictException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (AgentExecutionRecoveryConflictException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (InvalidOperationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (IOException)
        {
            return Problem(
                "The agent execution service is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpDelete("{conversationId:guid}")]
    public async Task<IActionResult> Delete(
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        try
        {
            await conversationService.DeleteAsync(
                CurrentUserId(),
                workspaceId,
                conversationId,
                cancellationToken);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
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
