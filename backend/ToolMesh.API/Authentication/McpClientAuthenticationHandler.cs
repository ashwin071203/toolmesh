using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.API.Authentication;

public static class McpClientAuthenticationDefaults
{
    public const string Scheme = "McpClient";
    public const string ClientIdClaim = "mcp_client_id";
    public const string WorkspaceIdClaim = "mcp_workspace_id";
    public const string ScopeClaim = "scope";
    public const string WorkspaceReadScope = "workspace:read";
    public const string ToolInvokeScope = "tool:invoke";
}

public sealed class McpClientAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IMcpGatewayRepository _gatewayRepository;

    public McpClientAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IMcpGatewayRepository gatewayRepository)
        : base(options, logger, encoder)
    {
        _gatewayRepository = gatewayRepository;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!System.Net.Http.Headers.AuthenticationHeaderValue.TryParse(
                Request.Headers.Authorization,
                out var authorization) ||
            !string.Equals(authorization.Scheme, "Basic", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(authorization.Parameter))
        {
            return AuthenticateResult.NoResult();
        }

        string credentialPair;
        try
        {
            credentialPair = new UTF8Encoding(false, true)
                .GetString(Convert.FromBase64String(authorization.Parameter));
        }
        catch (FormatException)
        {
            return AuthenticateResult.Fail("Invalid MCP client credentials.");
        }
        catch (DecoderFallbackException)
        {
            return AuthenticateResult.Fail("Invalid MCP client credentials.");
        }

        var separator = credentialPair.IndexOf(':');
        if (separator <= 0 || separator == credentialPair.Length - 1)
        {
            return AuthenticateResult.Fail("Invalid MCP client credentials.");
        }

        var clientId = credentialPair[..separator];
        var secret = credentialPair[(separator + 1)..];
        var client = await _gatewayRepository.GetClientByClientIdAsync(clientId, Context.RequestAborted);

        if (client is null ||
            client.Status != McpClientStatus.Active ||
            client.RevokedAt is not null ||
            client.WorkspaceId == Guid.Empty)
        {
            return AuthenticateResult.Fail("Invalid MCP client credentials.");
        }

        var now = DateTime.UtcNow;
        var validCredential = client.Credentials.Any(credential =>
            string.Equals(credential.Scheme, "mcp-client-secret", StringComparison.Ordinal) &&
            credential.RevokedAt is null &&
            (credential.ExpiresAt is null || credential.ExpiresAt.Value > now) &&
            BCrypt.Net.BCrypt.Verify(secret, credential.SecretHash));

        if (!validCredential)
        {
            return AuthenticateResult.Fail("Invalid MCP client credentials.");
        }

        var claims = new List<Claim>
        {
            new(McpClientAuthenticationDefaults.ClientIdClaim, client.ClientId),
            new(McpClientAuthenticationDefaults.WorkspaceIdClaim, client.WorkspaceId.ToString()),
            new(ClaimTypes.NameIdentifier, client.Id.ToString()),
        };
        claims.AddRange(ParseScopes(client.AllowedScopes)
            .Select(scope => new Claim(McpClientAuthenticationDefaults.ScopeClaim, scope)));

        var identity = new ClaimsIdentity(claims, McpClientAuthenticationDefaults.Scheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, McpClientAuthenticationDefaults.Scheme);
        return AuthenticateResult.Success(ticket);
    }

    internal static IReadOnlyCollection<string> ParseScopes(string? allowedScopes)
    {
        return (allowedScopes ?? string.Empty)
            .Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}
