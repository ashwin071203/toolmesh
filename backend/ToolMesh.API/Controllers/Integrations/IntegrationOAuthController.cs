using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.API.Controllers;

[ApiController]
[Route("api/v1/integrations")]
public sealed class IntegrationOAuthController(
    IIntegrationOAuthService integrationOAuthService,
    IConfiguration configuration,
    ILogger<IntegrationOAuthController> logger) : ControllerBase
{
    [Authorize]
    [HttpGet("catalog")]
    public ActionResult<IReadOnlyList<IntegrationProviderCatalogDto>> GetCatalog()
    {
        return Ok(integrationOAuthService.GetCatalog());
    }

    [Authorize]
    [HttpPost("{workspaceId:guid}/{provider}/authorization")]
    public async Task<ActionResult<IntegrationAuthorizationUrlResponse>> CreateAuthorizationUrl(
        Guid workspaceId,
        string provider,
        CancellationToken cancellationToken)
    {
        if (!TryParseProvider(provider, out var integrationProvider))
        {
            return NotFound();
        }

        var userId = Guid.Parse(
            User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
        try
        {
            var authorizationUrl = await integrationOAuthService.CreateAuthorizationUrlAsync(
                userId,
                workspaceId,
                integrationProvider,
                cancellationToken);
            return Ok(new IntegrationAuthorizationUrlResponse(authorizationUrl));
        }
        catch (IntegrationOAuthException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [AllowAnonymous]
    [HttpGet("{provider}/callback")]
    public async Task<IActionResult> Callback(
        string provider,
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        if (!TryParseProvider(provider, out var integrationProvider))
        {
            return Redirect(BuildFrontendRedirect(provider, "failed"));
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            logger.LogWarning(
                "{Provider} OAuth callback returned provider error {OAuthError}.",
                integrationProvider,
                error.Length > 64 ? error[..64] : error);
            return Redirect(BuildFrontendRedirect(integrationProvider.ToString(), "denied"));
        }

        try
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state))
            {
                return Redirect(BuildFrontendRedirect(integrationProvider.ToString(), "failed"));
            }

            await integrationOAuthService.CompleteAuthorizationAsync(
                integrationProvider,
                code,
                state,
                cancellationToken);
            return Redirect(BuildFrontendRedirect(integrationProvider.ToString(), "connected"));
        }
        catch (IntegrationOAuthException exception)
        {
            // Messages are written for administrators and never include tokens or secrets.
            logger.LogWarning(
                "{Provider} OAuth callback could not complete: {Reason}",
                integrationProvider,
                exception.Message);
            return Redirect(BuildFrontendRedirect(integrationProvider.ToString(), "failed", exception.Message));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "{Provider} OAuth callback failed unexpectedly.", integrationProvider);
            return Redirect(BuildFrontendRedirect(
                integrationProvider.ToString(),
                "failed",
                "The connection could not be saved. Check the API window for details."));
        }
    }

    private string BuildFrontendRedirect(string provider, string status, string? message = null)
    {
        var configuredUri = configuration["Integrations:FrontendCallbackUri"]
            ?? "http://localhost:5173/";
        if (!Uri.TryCreate(configuredUri, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps &&
             !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new InvalidOperationException(
                "Integrations:FrontendCallbackUri must be HTTPS (HTTP is allowed for localhost development).");
        }

        // Land on the Integration hub, where the outcome message is displayed.
        var builder = new UriBuilder(new Uri(uri, "integrations"))
        {
            Query = $"integration={Uri.EscapeDataString(provider)}&status={Uri.EscapeDataString(status)}" +
                (string.IsNullOrWhiteSpace(message)
                    ? string.Empty
                    : $"&message={Uri.EscapeDataString(message.Length > 300 ? message[..300] : message)}"),
        };
        return builder.Uri.AbsoluteUri;
    }

    private static bool TryParseProvider(string value, out IntegrationProvider provider)
    {
        if (Enum.TryParse(value, ignoreCase: true, out provider) &&
            Enum.IsDefined(typeof(IntegrationProvider), provider))
        {
            return true;
        }

        provider = default;
        return false;
    }
}
