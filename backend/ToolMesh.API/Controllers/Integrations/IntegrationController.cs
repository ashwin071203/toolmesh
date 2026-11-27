using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/integrations")]
public sealed class IntegrationController : ControllerBase
{
    private readonly IIntegrationService _integrationService;

    public IntegrationController(IIntegrationService integrationService)
    {
        _integrationService = integrationService;
    }

    [HttpGet("{workspaceId:guid}")]
    public async Task<ActionResult<IReadOnlyList<IntegrationConnectionDto>>> List(Guid workspaceId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var integrations = await _integrationService.ListAsync(userId, workspaceId, cancellationToken);
        return Ok(integrations);
    }

    [HttpPost("{workspaceId:guid}/{connectionId:guid}/health")]
    public async Task<ActionResult<IntegrationConnectionDto>> RefreshHealth(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        var integration = await _integrationService.RefreshHealthAsync(userId, workspaceId, connectionId, cancellationToken);
        return Ok(integration);
    }

    [HttpDelete("{workspaceId:guid}/{connectionId:guid}")]
    public async Task<IActionResult> Remove(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("User is not authenticated."));
        await _integrationService.RemoveAsync(userId, workspaceId, connectionId, cancellationToken);
        return NoContent();
    }
}
