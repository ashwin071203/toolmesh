using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces/{workspaceId:guid}/knowledge")]
public sealed class KnowledgeController(
    IKnowledgeService knowledgeService,
    IKnowledgeAnswerService knowledgeAnswerService,
    IKnowledgeRagEvaluationService ragEvaluationService) : ControllerBase
{
    [HttpGet("traces")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeRetrievalTraceDto>>> ListTraces(
        Guid workspaceId,
        [FromQuery] int limit = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await knowledgeAnswerService.ListRecentTracesAsync(
                GetUserId(),
                workspaceId,
                limit,
                cancellationToken));
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("answers")]
    public async Task<ActionResult<KnowledgeAnswerDto>> Ask(
        Guid workspaceId,
        [FromBody] AskKnowledgeQuestionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await knowledgeAnswerService.AskAsync(
                GetUserId(),
                workspaceId,
                request.Question,
                cancellationToken));
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (IOException)
        {
            return Problem(
                "Knowledge answering is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpPost("documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(KnowledgeService.MaximumDocumentSizeBytes + 64 * 1024)]
    public async Task<ActionResult<KnowledgeDocumentDto>> Upload(
        Guid workspaceId,
        [FromForm] UploadKnowledgeDocumentRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null)
        {
            return Problem("A document file is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            await using var stream = request.File.OpenReadStream();
            var result = await knowledgeService.UploadAsync(
                GetUserId(),
                workspaceId,
                request.File.FileName,
                request.File.ContentType,
                request.Category,
                request.IsPrivate,
                stream,
                cancellationToken);
            return Accepted(result);
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (IOException)
        {
            return Problem(
                "The document could not be stored right now. Please try again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("documents")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeDocumentDto>>> List(
        Guid workspaceId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? category = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var documents = await knowledgeService.ListAsync(
                GetUserId(),
                workspaceId,
                category,
                page,
                pageSize,
                cancellationToken);
            return Ok(documents);
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeSearchHit>>> Search(
        Guid workspaceId,
        [FromQuery] string query,
        [FromQuery] int limit = 20,
        [FromQuery] string? category = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var results = await knowledgeService.SearchAsync(
                GetUserId(),
                workspaceId,
                query,
                category,
                limit,
                cancellationToken);
            return Ok(results);
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (IOException)
        {
            return Problem(
                "Knowledge search is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpPost("evaluations")]
    public async Task<ActionResult<KnowledgeRagEvaluationDto>> RunEvaluation(
        Guid workspaceId,
        [FromBody] RunKnowledgeRagEvaluationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await ragEvaluationService.RunAsync(
                GetUserId(),
                workspaceId,
                request,
                cancellationToken);
            return Ok(result);
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (IOException)
        {
            return Problem(
                "RAG evaluation is temporarily unavailable.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet("evaluations")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeRagEvaluationDto>>> ListEvaluations(
        Guid workspaceId,
        [FromQuery] int limit = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await ragEvaluationService.ListAsync(
                GetUserId(),
                workspaceId,
                limit,
                cancellationToken));
        }
        catch (KnowledgeValidationException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("documents/{documentId:guid}/reindex")]
    public async Task<IActionResult> Reindex(
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await knowledgeService.ReindexAsync(GetUserId(), workspaceId, documentId, cancellationToken);
            return Accepted();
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

    [HttpDelete("documents/{documentId:guid}")]
    public async Task<IActionResult> Delete(
        Guid workspaceId,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        try
        {
            await knowledgeService.DeleteAsync(GetUserId(), workspaceId, documentId, cancellationToken);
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
        catch (IOException)
        {
            return Problem(
                "The document could not be deleted from object storage.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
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

public sealed class UploadKnowledgeDocumentRequest
{
    public IFormFile? File { get; set; }
    public string Category { get; set; } = "General";
    public bool IsPrivate { get; set; }
}

public sealed class AskKnowledgeQuestionRequest
{
    public string Question { get; set; } = string.Empty;
}
