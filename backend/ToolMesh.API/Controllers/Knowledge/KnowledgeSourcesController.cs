using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces/{workspaceId:guid}/knowledge/sources")]
public sealed class KnowledgeSourcesController(IKnowledgeSourceService knowledgeSourceService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<KnowledgeSourceDto>>> List(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await knowledgeSourceService.ListAsync(GetUserId(), workspaceId, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<KnowledgeSourceDto>> RegisterNotionPage(
        Guid workspaceId,
        [FromBody] RegisterNotionKnowledgeSourceRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var source = await knowledgeSourceService.RegisterNotionPageAsync(
                GetUserId(),
                workspaceId,
                request.PageId,
                cancellationToken);
            return Accepted(source);
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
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

    [HttpPost("connected")]
    public async Task<ActionResult<KnowledgeSourceDto>> RegisterConnectedSource(
        Guid workspaceId,
        [FromBody] RegisterConnectedKnowledgeSourceRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var source = await knowledgeSourceService.RegisterSourceAsync(
                GetUserId(),
                workspaceId,
                request.Provider,
                request.SourceId,
                cancellationToken);
            return Accepted(source);
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (IntegrationCredentialRequiresReauthorizationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (HttpRequestException)
        {
            return Problem(
                "The provider could not be reached to look up this source. Try again in a moment.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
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

    [HttpPost("{sourceId:guid}/sync")]
    public async Task<ActionResult<KnowledgeSourceDto>> RequestSync(
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Accepted(await knowledgeSourceService.RequestSyncAsync(
                GetUserId(),
                workspaceId,
                sourceId,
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
            return Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    [HttpDelete("{sourceId:guid}")]
    public async Task<IActionResult> Delete(
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        try
        {
            await knowledgeSourceService.DeleteAsync(
                GetUserId(),
                workspaceId,
                sourceId,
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
    }

    private Guid GetUserId()
    {
        var claim = User.FindFirst("sub") ?? User.FindFirst(ClaimTypes.NameIdentifier);
        return claim is not null && Guid.TryParse(claim.Value, out var userId)
            ? userId
            : throw new InvalidOperationException("User is not authenticated.");
    }
}

public sealed class RegisterNotionKnowledgeSourceRequest
{
    public string PageId { get; set; } = string.Empty;
}

public sealed class RegisterConnectedKnowledgeSourceRequest
{
    public string Provider { get; set; } = string.Empty;
    public string SourceId { get; set; } = string.Empty;
}
