using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/workspaces/{workspaceId:guid}/audit")]
public sealed class AuditController(IAuditService auditService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AuditEventPageDto>> List(
        Guid workspaceId,
        [FromQuery] AuditQueryRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await auditService.ListAsync(
                CurrentUserId(),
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
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        Guid workspaceId,
        [FromQuery] AuditQueryRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var csv = await auditService.ExportCsvAsync(
                CurrentUserId(),
                workspaceId,
                request,
                cancellationToken);
            return File(
                Encoding.UTF8.GetBytes(csv),
                "text/csv; charset=utf-8",
                $"toolmesh-audit-{workspaceId:D}.csv");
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

    private Guid CurrentUserId() =>
        Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
}
