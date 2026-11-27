using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class SlackOAuthProvider(HttpClient httpClient, IConfiguration configuration)
    : IIntegrationOAuthProvider, IIntegrationTokenRefresher
{
    public IReadOnlyCollection<IntegrationProvider> Providers => [IntegrationProvider.Slack];

    public bool IsConfigured(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return HasSetting("Integrations:Slack:ClientId")
            && HasSetting("Integrations:Slack:ClientSecret")
            && Uri.TryCreate(configuration["Integrations:Slack:RedirectUri"], UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps;
    }

    public bool SupportsPkce(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return true;
    }

    public string CreateAuthorizationUrl(IntegrationProvider provider, string state, string? codeChallenge)
    {
        EnsureProvider(provider);
        if (string.IsNullOrWhiteSpace(codeChallenge))
        {
            throw new IntegrationOAuthException("Slack authorization requires PKCE.");
        }

        var query = new Dictionary<string, string>
        {
            ["client_id"] = RequiredSetting("Integrations:Slack:ClientId"),
            ["redirect_uri"] = GetRedirectUri().AbsoluteUri,
            ["scope"] = "users:read,channels:read,channels:history",
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
        };
        return "https://slack.com/oauth/v2/authorize?" + EncodeQuery(query);
    }

    public async Task<IntegrationOAuthToken> ExchangeCodeAsync(
        IntegrationProvider provider,
        string code,
        string? codeVerifier,
        CancellationToken cancellationToken)
    {
        EnsureProvider(provider);
        if (string.IsNullOrWhiteSpace(codeVerifier))
        {
            throw new IntegrationOAuthException("Slack authorization requires a PKCE verifier.");
        }

        var fields = new Dictionary<string, string>
        {
            ["code"] = code,
            ["redirect_uri"] = GetRedirectUri().AbsoluteUri,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = codeVerifier,
        };
        HttpResponseMessage response;
        try
        {
            response = await SendTokenRequestAsync(fields, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new IntegrationOAuthException("Slack could not be reached to complete authorization.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new IntegrationOAuthException("Slack could not complete authorization.");
            }

            SlackTokenResponse token;
            try
            {
                token = await ReadTokenResponseAsync(response, cancellationToken);
            }
            catch (JsonException)
            {
                throw new IntegrationOAuthException("Slack returned an invalid OAuth response.");
            }

            if (!token.Ok || string.IsNullOrWhiteSpace(token.AccessToken) ||
                (token.ExpiresIn is > 0 && string.IsNullOrWhiteSpace(token.RefreshToken)))
            {
                throw new IntegrationOAuthException("Slack did not return a usable access token.");
            }

            return ToIntegrationToken(token);
        }
    }

    public async Task<IntegrationOAuthToken> RefreshAsync(
        IntegrationProvider provider,
        string refreshToken,
        CancellationToken cancellationToken)
    {
        EnsureProvider(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        using var response = await SendTokenRequestAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
            },
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Slack rejected this connection's refresh token. Reauthorize it to continue.");
        }

        SlackTokenResponse token;
        try
        {
            token = await ReadTokenResponseAsync(response, cancellationToken);
        }
        catch (JsonException)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Slack returned an invalid refresh response. Reauthorize this connection.");
        }

        if (!token.Ok ||
            string.IsNullOrWhiteSpace(token.AccessToken) ||
            string.IsNullOrWhiteSpace(token.RefreshToken) ||
            token.ExpiresIn is not > 0)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Slack could not refresh this connection. Reauthorize it to continue.");
        }

        return ToIntegrationToken(token);
    }

    public bool SupportsRevocation(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return true;
    }

    public async Task RevokeAsync(
        IntegrationProvider provider,
        string accessToken,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        EnsureProvider(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth.revoke");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new IntegrationOAuthException("Slack could not revoke this integration token.");
        }

        var result = await response.Content.ReadFromJsonAsync<SlackRevokeResponse>(
            cancellationToken: cancellationToken);
        if (result is null || (!result.Ok && result.Error != "invalid_auth"))
        {
            throw new IntegrationOAuthException("Slack could not revoke this integration token.");
        }
    }

    private async Task<HttpResponseMessage> SendTokenRequestAsync(
        Dictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/oauth.v2.access")
        {
            Content = new FormUrlEncodedContent(fields),
        };
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{RequiredSetting("Integrations:Slack:ClientId")}:{RequiredSetting("Integrations:Slack:ClientSecret")}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return await httpClient.SendAsync(request, cancellationToken);
    }

    private static async Task<SlackTokenResponse> ReadTokenResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<SlackTokenResponse>(
            cancellationToken: cancellationToken)
            ?? throw new JsonException("Slack returned an empty OAuth response.");

    private static IntegrationOAuthToken ToIntegrationToken(SlackTokenResponse token)
    {
        var now = DateTime.UtcNow;
        return new IntegrationOAuthToken(
            token.AccessToken!,
            token.RefreshToken,
            token.Scope,
            token.ExpiresIn is > 0 ? now.AddSeconds(token.ExpiresIn.Value) : null,
            token.RefreshTokenExpiresIn is > 0 ? now.AddSeconds(token.RefreshTokenExpiresIn.Value) : null,
            token.Team?.Id,
            token.Team?.Name);
    }

    private bool HasSetting(string key) => !string.IsNullOrWhiteSpace(configuration[key]);

    private string RequiredSetting(string key) =>
        configuration[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"{key} must be configured to use Slack OAuth.");

    private Uri GetRedirectUri()
    {
        var value = RequiredSetting("Integrations:Slack:RedirectUri");
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException(
                "Integrations:Slack:RedirectUri must use HTTPS as required by Slack.");
        }

        return uri;
    }

    private static string EncodeQuery(IEnumerable<KeyValuePair<string, string>> query) =>
        string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

    private static void EnsureProvider(IntegrationProvider provider)
    {
        if (provider != IntegrationProvider.Slack)
        {
            throw new ArgumentOutOfRangeException(nameof(provider), provider, "This OAuth client only supports Slack.");
        }
    }

    private sealed record SlackTokenResponse(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("scope")] string? Scope,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("refresh_token_expires_in")] int? RefreshTokenExpiresIn,
        [property: JsonPropertyName("team")] SlackTeam? Team,
        [property: JsonPropertyName("error")] string? Error);

    private sealed record SlackTeam(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name);

    private sealed record SlackRevokeResponse(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("error")] string? Error);
}
