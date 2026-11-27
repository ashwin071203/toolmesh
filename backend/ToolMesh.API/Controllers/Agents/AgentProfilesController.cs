using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces/{workspaceId:guid}/agent-profiles")]
public sealed class AgentProfilesController(IAgentProfileService agentProfileService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AgentProfileDto>>> List(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        try
        {
            var profiles = await agentProfileService.ListAsync(
                CurrentUserId(),
                workspaceId,
                cancellationToken);
            return Ok(profiles);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("{profileId:guid}")]
    public async Task<ActionResult<AgentProfileDto>> Get(
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken)
    {
        try
        {
            var profile = await agentProfileService.GetAsync(
                CurrentUserId(),
                workspaceId,
                profileId,
                cancellationToken);
            return Ok(profile);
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

    [HttpPost]
    public async Task<ActionResult<AgentProfileDto>> Create(
        Guid workspaceId,
        [FromBody] SaveAgentProfileRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var profile = await agentProfileService.CreateAsync(
                CurrentUserId(),
                workspaceId,
                request,
                cancellationToken);
            return CreatedAtAction(
                nameof(Get),
                new { workspaceId, profileId = profile.Id },
                profile);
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

    [HttpPut("{profileId:guid}")]
    public async Task<ActionResult<AgentProfileDto>> Update(
        Guid workspaceId,
        Guid profileId,
        [FromBody] SaveAgentProfileRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var profile = await agentProfileService.UpdateAsync(
                CurrentUserId(),
                workspaceId,
                profileId,
                request,
                cancellationToken);
            return Ok(profile);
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

    [HttpDelete("{profileId:guid}")]
    public async Task<IActionResult> Delete(
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken)
    {
        try
        {
            await agentProfileService.DeleteAsync(
                CurrentUserId(),
                workspaceId,
                profileId,
                cancellationToken);
            return NoContent();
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

    private Guid CurrentUserId() =>
        Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
}
