using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class GitHubOAuthTokenClient(HttpClient httpClient, IConfiguration configuration)
    : IIntegrationOAuthProvider, IIntegrationTokenRefresher
{
    public IReadOnlyCollection<IntegrationProvider> Providers => [IntegrationProvider.GitHub];

    public string CreateAuthorizationUrl(string state, string codeChallenge)
    {
        return CreateAuthorizationUrl(IntegrationProvider.GitHub, state, codeChallenge);
    }

    public bool IsConfigured(IntegrationProvider provider)
    {
        EnsureProvider(provider);
        return !string.IsNullOrWhiteSpace(configuration["Integrations:GitHub:ClientId"])
            && !string.IsNullOrWhiteSpace(configuration["Integrations:GitHub:ClientSecret"])
            && IsAllowedRedirectUri(configuration["Integrations:GitHub:RedirectUri"]);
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
            throw new IntegrationOAuthException("GitHub authorization requires PKCE.");
        }

        var clientId = RequiredSetting("Integrations:GitHub:ClientId");
        _ = RequiredSetting("Integrations:GitHub:ClientSecret");
        var redirectUri = ValidateRedirectUri(RequiredSetting("Integrations:GitHub:RedirectUri"));

        return "https://github.com/login/oauth/authorize" +
            $"?client_id={Uri.EscapeDataString(clientId)}" +
            $"&redirect_uri={Uri.EscapeDataString(redirectUri.AbsoluteUri)}" +
            $"&scope={Uri.EscapeDataString("read:user offline_access")}" +
            $"&state={Uri.EscapeDataString(state)}" +
            $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
            "&code_challenge_method=S256";
    }

    public async Task<IntegrationOAuthToken> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        CancellationToken cancellationToken)
    {
        return await ExchangeCodeAsync(IntegrationProvider.GitHub, code, codeVerifier, cancellationToken);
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
            throw new IntegrationOAuthException("GitHub authorization requires a PKCE verifier.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "login/oauth/access_token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = RequiredSetting("Integrations:GitHub:ClientId"),
                ["client_secret"] = RequiredSetting("Integrations:GitHub:ClientSecret"),
                ["code"] = code,
                ["redirect_uri"] = ValidateRedirectUri(
                    RequiredSetting("Integrations:GitHub:RedirectUri")).AbsoluteUri,
                ["code_verifier"] = codeVerifier,
            }),
        };
        request.Headers.Accept.ParseAdd("application/json");

        HttpResponseMessage response;
        try
        {
            response = await SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new IntegrationOAuthException("GitHub could not be reached to complete authorization.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new IntegrationOAuthException("GitHub could not complete authorization.");
            }

            GitHubTokenResponse token;
            try
            {
                token = await ReadTokenResponseAsync(response, cancellationToken);
            }
            catch (JsonException)
            {
                throw new IntegrationOAuthException("GitHub returned an invalid OAuth response.");
            }

            if (!string.IsNullOrWhiteSpace(token.Error) ||
                string.IsNullOrWhiteSpace(token.AccessToken) ||
                !string.Equals(token.TokenType, "bearer", StringComparison.OrdinalIgnoreCase))
            {
                throw new IntegrationOAuthException("GitHub did not return a valid access token.");
            }

            return ToIntegrationToken(token);
        }
    }

    public Task<IntegrationOAuthToken> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        return RefreshAsync(IntegrationProvider.GitHub, refreshToken, cancellationToken);
    }

    public async Task<IntegrationOAuthToken> RefreshAsync(
        IntegrationProvider provider,
        string refreshToken,
        CancellationToken cancellationToken)
    {
        EnsureProvider(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, "login/oauth/access_token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = RequiredSetting("Integrations:GitHub:ClientId"),
                ["client_secret"] = RequiredSetting("Integrations:GitHub:ClientSecret"),
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
            }),
        };
        request.Headers.Accept.ParseAdd("application/json");

        using var response = await SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "GitHub rejected this connection's refresh token. Reauthorize it to continue.");
        }

        GitHubTokenResponse token;
        try
        {
            token = await ReadTokenResponseAsync(response, cancellationToken);
        }
        catch (JsonException)
        {
            throw new IntegrationTokenRefreshRejectedException(
                "GitHub returned an invalid refresh response. Reauthorize this connection.");
        }

        if (!string.IsNullOrWhiteSpace(token.Error) ||
            string.IsNullOrWhiteSpace(token.AccessToken) ||
            string.IsNullOrWhiteSpace(token.RefreshToken) ||
            token.ExpiresIn is not > 0 ||
            token.RefreshTokenExpiresIn is not > 0 ||
            !string.Equals(token.TokenType, "bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new IntegrationTokenRefreshRejectedException(
                "GitHub could not refresh this connection. Reauthorize it to continue.");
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

        var clientId = Uri.EscapeDataString(RequiredSetting("Integrations:GitHub:ClientId"));
        var clientSecret = RequiredSetting("Integrations:GitHub:ClientSecret");
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"https://api.github.com/applications/{clientId}/token")
        {
            Content = JsonContent.Create(new { access_token = accessToken }),
        };
        var credentials = Convert.ToBase64String(
            System.Text.Encoding.UTF8.GetBytes($"{configuration["Integrations:GitHub:ClientId"]}:{clientSecret}"));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            throw new IntegrationOAuthException("GitHub could not revoke this integration token.");
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new HttpRequestException("GitHub could not be reached to process OAuth.", exception);
        }
    }

    private static async Task<GitHubTokenResponse> ReadTokenResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        return await response.Content.ReadFromJsonAsync<GitHubTokenResponse>(
            cancellationToken: cancellationToken)
            ?? throw new JsonException("GitHub returned an empty OAuth response.");
    }

    private static IntegrationOAuthToken ToIntegrationToken(GitHubTokenResponse token)
    {
        var now = DateTime.UtcNow;
        return new IntegrationOAuthToken(
            token.AccessToken!,
            token.RefreshToken,
            token.Scope,
            token.ExpiresIn is > 0 ? now.AddSeconds(token.ExpiresIn.Value) : null,
            token.RefreshTokenExpiresIn is > 0 ? now.AddSeconds(token.RefreshTokenExpiresIn.Value) : null);
    }

    private string RequiredSetting(string key)
    {
        return configuration[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"{key} must be configured to use GitHub OAuth.");
    }

    private static void EnsureProvider(IntegrationProvider provider)
    {
        if (provider != IntegrationProvider.GitHub)
        {
            throw new ArgumentOutOfRangeException(nameof(provider), provider, "This OAuth client only supports GitHub.");
        }
    }

    private static Uri ValidateRedirectUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps &&
             !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new InvalidOperationException(
                "Integrations:GitHub:RedirectUri must be HTTPS (HTTP is allowed for localhost development).");
        }

        return uri;
    }

    private static bool IsAllowedRedirectUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    private sealed record GitHubTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("scope")] string? Scope,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("refresh_token_expires_in")] int? RefreshTokenExpiresIn,
        [property: JsonPropertyName("error")] string? Error);
}
