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

public sealed class NotionOAuthProvider(HttpClient httpClient, IConfiguration configuration)
    : IIntegrationOAuthProvider, IIntegrationTokenRefresher
{
    public IReadOnlyCollection<IntegrationProvider> Providers => [IntegrationProvider.Notion];

    public bool IsConfigured(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return HasSetting("Integrations:Notion:ClientId")
            && HasSetting("Integrations:Notion:ClientSecret")
            && IsAllowedRedirectUri(configuration["Integrations:Notion:RedirectUri"]);
    }

    public bool SupportsPkce(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return false;
    }

    public string CreateAuthorizationUrl(IntegrationProvider provider, string state, string? codeChallenge)
    {
        EnsureProvider(provider);
        var query = new Dictionary<string, string>
        {
            ["client_id"] = RequiredSetting("Integrations:Notion:ClientId"),
            ["response_type"] = "code",
            ["owner"] = "user",
            ["redirect_uri"] = GetRedirectUri().AbsoluteUri,
            ["state"] = state,
        };
        return "https://api.notion.com/v1/oauth/authorize?" + EncodeQuery(query);
    }

    public async Task<IntegrationOAuthToken> ExchangeCodeAsync(
        IntegrationProvider provider,
        string code,
        string? codeVerifier,
        CancellationToken cancellationToken)
    {
        EnsureProvider(provider);
        var fields = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = GetRedirectUri().AbsoluteUri,
        };

        HttpResponseMessage response;
        try
        {
            response = await SendTokenRequestAsync(fields, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new IntegrationOAuthException("Notion could not be reached to complete authorization.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new IntegrationOAuthException("Notion could not complete authorization.");
            }

            NotionTokenResponse token;
            try
            {
                token = await ReadTokenResponseAsync(response, cancellationToken);
            }
            catch (JsonException)
            {
                throw new IntegrationOAuthException("Notion returned an invalid OAuth response.");
            }

            if (string.IsNullOrWhiteSpace(token.AccessToken) ||
                !string.Equals(token.TokenType, "bearer", StringComparison.OrdinalIgnoreCase))
            {
                throw new IntegrationOAuthException("Notion did not return a valid access token.");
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
                "Notion rejected this connection's refresh token. Reauthorize it to continue.");
        }

        NotionTokenResponse token;
        try
        {
            token = await ReadTokenResponseAsync(response, cancellationToken);
        }
        catch (JsonException)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Notion returned an invalid refresh response. Reauthorize this connection.");
        }

        if (string.IsNullOrWhiteSpace(token.AccessToken) ||
            !string.Equals(token.TokenType, "bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Notion could not refresh this connection. Reauthorize it to continue.");
        }

        return ToIntegrationToken(token);
    }

    public bool SupportsRevocation(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return false;
    }

    public Task RevokeAsync(
        IntegrationProvider provider,
        string accessToken,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        EnsureProvider(provider);
        throw new NotSupportedException(
            "Notion connections must be revoked from the Notion integrations settings.");
    }

    private async Task<HttpResponseMessage> SendTokenRequestAsync(
        Dictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/oauth/token")
        {
            Content = JsonContent.Create(fields),
        };
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{RequiredSetting("Integrations:Notion:ClientId")}:{RequiredSetting("Integrations:Notion:ClientSecret")}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Headers.TryAddWithoutValidation("Notion-Version", "2026-03-11");
        return await httpClient.SendAsync(request, cancellationToken);
    }

    private static async Task<NotionTokenResponse> ReadTokenResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<NotionTokenResponse>(
            cancellationToken: cancellationToken)
            ?? throw new JsonException("Notion returned an empty OAuth response.");

    private static IntegrationOAuthToken ToIntegrationToken(NotionTokenResponse token)
    {
        var now = DateTime.UtcNow;
        return new IntegrationOAuthToken(
            token.AccessToken!,
            token.RefreshToken,
            null,
            token.ExpiresIn is > 0 ? now.AddSeconds(token.ExpiresIn.Value) : null,
            token.RefreshTokenExpiresIn is > 0 ? now.AddSeconds(token.RefreshTokenExpiresIn.Value) : null,
            token.BotId,
            token.WorkspaceName);
    }

    private bool HasSetting(string key) => !string.IsNullOrWhiteSpace(configuration[key]);

    private string RequiredSetting(string key) =>
        configuration[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"{key} must be configured to use Notion OAuth.");

    private Uri GetRedirectUri()
    {
        var value = RequiredSetting("Integrations:Notion:RedirectUri");
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps &&
             !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new InvalidOperationException(
                "Integrations:Notion:RedirectUri must be HTTPS (HTTP is allowed for localhost development).");
        }

        return uri;
    }

    private static bool IsAllowedRedirectUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    private static string EncodeQuery(IEnumerable<KeyValuePair<string, string>> query) =>
        string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

    private static void EnsureProvider(IntegrationProvider provider)
    {
        if (provider != IntegrationProvider.Notion)
        {
            throw new ArgumentOutOfRangeException(nameof(provider), provider, "This OAuth client only supports Notion.");
        }
    }

    private sealed record NotionTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("refresh_token_expires_in")] int? RefreshTokenExpiresIn,
        [property: JsonPropertyName("bot_id")] string? BotId,
        [property: JsonPropertyName("workspace_id")] string? WorkspaceId,
        [property: JsonPropertyName("workspace_name")] string? WorkspaceName);
}
