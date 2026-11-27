using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class GoogleOAuthProvider(HttpClient httpClient, IConfiguration configuration)
    : IIntegrationOAuthProvider, IIntegrationTokenRefresher
{
    private static readonly IntegrationProvider[] SupportedProviders =
        [IntegrationProvider.Gmail, IntegrationProvider.GoogleDrive];

    public IReadOnlyCollection<IntegrationProvider> Providers => SupportedProviders;

    public bool IsConfigured(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return HasSetting("Integrations:Google:ClientId")
            && HasSetting("Integrations:Google:ClientSecret")
            && IsAllowedRedirectUri(configuration[$"Integrations:{provider}:RedirectUri"]);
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
            throw new IntegrationOAuthException("Google authorization requires PKCE.");
        }

        var query = new Dictionary<string, string>
        {
            ["client_id"] = RequiredSetting("Integrations:Google:ClientId"),
            ["redirect_uri"] = GetRedirectUri(provider).AbsoluteUri,
            ["response_type"] = "code",
            ["scope"] = GetScopes(provider),
            ["access_type"] = "offline",
            ["prompt"] = "consent",
            ["include_granted_scopes"] = "true",
            ["state"] = state,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
        };
        return "https://accounts.google.com/o/oauth2/v2/auth?" + EncodeQuery(query);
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
            throw new IntegrationOAuthException("Google authorization requires a PKCE verifier.");
        }

        using var response = await SendExchangeRequestAsync(code, codeVerifier, provider, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            // Google's error code (invalid_grant, redirect_uri_mismatch, invalid_client, …)
            // contains no credentials and tells the administrator what to fix.
            string? errorCode = null;
            try
            {
                using var error = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);
                if (error.RootElement.TryGetProperty("error", out var errorElement) &&
                    errorElement.ValueKind == JsonValueKind.String)
                {
                    errorCode = errorElement.GetString();
                }
            }
            catch (JsonException)
            {
            }

            throw new IntegrationOAuthException(errorCode switch
            {
                "redirect_uri_mismatch" =>
                    $"Google rejected the callback address. Add {GetRedirectUri(provider).AbsoluteUri} to the OAuth client's Authorized redirect URIs.",
                "invalid_client" or "unauthorized_client" =>
                    "Google rejected the OAuth client ID or secret. Check Integrations__Google__ClientId and ClientSecret.",
                "invalid_grant" =>
                    "Google reported the sign-in code as expired or already used. Connect again.",
                null => "Google could not complete authorization.",
                _ => $"Google could not complete authorization ({errorCode}).",
            });
        }

        var token = await ReadTokenResponseAsync(response, cancellationToken);
        if (string.IsNullOrWhiteSpace(token.AccessToken) ||
            token.ExpiresIn is not > 0 ||
            !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new IntegrationOAuthException("Google did not return a valid access token.");
        }

        return ToIntegrationToken(token);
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
                ["client_id"] = RequiredSetting("Integrations:Google:ClientId"),
                ["client_secret"] = RequiredSetting("Integrations:Google:ClientSecret"),
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
            },
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Google rejected this connection's refresh token. Reauthorize it to continue.");
        }

        GoogleTokenResponse token;
        try
        {
            token = await ReadTokenResponseAsync(response, cancellationToken);
        }
        catch (JsonException)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Google returned an invalid refresh response. Reauthorize this connection.");
        }

        if (string.IsNullOrWhiteSpace(token.AccessToken) ||
            token.ExpiresIn is not > 0 ||
            !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new IntegrationTokenRefreshRejectedException(
                "Google could not refresh this connection. Reauthorize it to continue.");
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
            "Google authorization is shared across Gmail and Drive; revoke it from the Google Account security settings.");
    }

    private async Task<HttpResponseMessage> SendTokenRequestAsync(
        Dictionary<string, string> values,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "token")
        {
            Content = new FormUrlEncodedContent(values),
        };
        return await httpClient.SendAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendExchangeRequestAsync(
        string code,
        string codeVerifier,
        IntegrationProvider provider,
        CancellationToken cancellationToken)
    {
        try
        {
            return await SendTokenRequestAsync(
                new Dictionary<string, string>
                {
                    ["code"] = code,
                    ["client_id"] = RequiredSetting("Integrations:Google:ClientId"),
                    ["client_secret"] = RequiredSetting("Integrations:Google:ClientSecret"),
                    ["redirect_uri"] = GetRedirectUri(provider).AbsoluteUri,
                    ["grant_type"] = "authorization_code",
                    ["code_verifier"] = codeVerifier,
                },
                cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new IntegrationOAuthException("Google could not be reached to complete authorization.");
        }
    }

    private static async Task<GoogleTokenResponse> ReadTokenResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<GoogleTokenResponse>(
            cancellationToken: cancellationToken)
            ?? throw new JsonException("Google returned an empty OAuth response.");

    private static IntegrationOAuthToken ToIntegrationToken(GoogleTokenResponse token)
    {
        var now = DateTime.UtcNow;
        return new IntegrationOAuthToken(
            token.AccessToken!,
            token.RefreshToken,
            token.Scope,
            token.ExpiresIn is > 0 ? now.AddSeconds(token.ExpiresIn.Value) : null,
            token.RefreshTokenExpiresIn is > 0 ? now.AddSeconds(token.RefreshTokenExpiresIn.Value) : null);
    }

    private bool HasSetting(string key) => !string.IsNullOrWhiteSpace(configuration[key]);

    private string RequiredSetting(string key) =>
        configuration[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"{key} must be configured to use Google OAuth.");

    private Uri GetRedirectUri(IntegrationProvider provider)
    {
        var value = RequiredSetting($"Integrations:{provider}:RedirectUri");
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps &&
             !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new InvalidOperationException(
                $"Integrations:{provider}:RedirectUri must be HTTPS (HTTP is allowed for localhost development).");
        }

        return uri;
    }

    private static bool IsAllowedRedirectUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    private static string GetScopes(IntegrationProvider provider) =>
        provider == IntegrationProvider.Gmail
            ? "openid email https://www.googleapis.com/auth/gmail.readonly"
            : "openid email https://www.googleapis.com/auth/drive.readonly";

    private static string EncodeQuery(IEnumerable<KeyValuePair<string, string>> query) =>
        string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

    private static void EnsureProvider(IntegrationProvider provider)
    {
        if (!SupportedProviders.Contains(provider))
        {
            throw new ArgumentOutOfRangeException(nameof(provider), provider, "This OAuth client only supports Google providers.");
        }
    }

    private sealed record GoogleTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("scope")] string? Scope,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("refresh_token_expires_in")] int? RefreshTokenExpiresIn);
}
