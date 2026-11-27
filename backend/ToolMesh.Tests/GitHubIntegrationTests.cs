using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Infrastructure.Integrations;

namespace ToolMesh.Tests;

public sealed class GitHubIntegrationTests
{
    [Fact]
    public async Task Connector_validates_token_and_returns_provider_identity()
    {
        HttpRequestMessage? capturedRequest = null;
        using var client = new HttpClient(new StubHttpMessageHandler(request =>
        {
            capturedRequest = request;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":42,\"login\":\"toolmesh-user\"}", Encoding.UTF8, "application/json"),
            };
            response.Headers.TryAddWithoutValidation("X-OAuth-Scopes", "read:user");
            return response;
        }))
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };
        var connector = new GitHubIntegrationConnector(client);

        var result = await connector.CheckAsync("github-token", CancellationToken.None);

        Assert.True(result.IsConnected);
        Assert.Equal("42", result.ExternalAccountId);
        Assert.Equal("toolmesh-user", result.AccountName);
        Assert.Equal("read:user", result.Scopes);
        Assert.Equal("Bearer", capturedRequest?.Headers.Authorization?.Scheme);
        Assert.Equal("github-token", capturedRequest?.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task Connector_rejects_an_invalid_token_without_exposing_provider_response()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.Unauthorized)))
        {
            BaseAddress = new Uri("https://api.github.com/"),
        };
        var connector = new GitHubIntegrationConnector(client);

        var result = await connector.CheckAsync("invalid-token", CancellationToken.None);

        Assert.False(result.IsConnected);
        Assert.Null(result.ExternalAccountId);
        Assert.DoesNotContain("invalid-token", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CredentialProtector_encrypts_and_authenticates_credentials()
    {
        var key = Convert.ToBase64String(Enumerable.Range(0, 32).Select(value => (byte)value).ToArray());
        var protector = CreateProtector(key);
        const string credential = "github-secret";

        var encrypted = protector.Protect(credential);

        Assert.DoesNotContain(credential, encrypted, StringComparison.Ordinal);
        Assert.Equal(credential, protector.Unprotect(encrypted));

        var otherProtector = CreateProtector(Convert.ToBase64String(Enumerable.Repeat((byte)7, 32).ToArray()));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => otherProtector.Unprotect(encrypted));
    }

    [Fact]
    public async Task OAuthClient_refreshes_tokens_and_rotates_the_refresh_token()
    {
        string? formBody = null;
        using var client = new HttpClient(new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            formBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"access_token\":\"new-access\",\"refresh_token\":\"new-refresh\",\"expires_in\":28800,\"refresh_token_expires_in\":15897600,\"token_type\":\"bearer\",\"scope\":\"read:user\"}",
                    Encoding.UTF8,
                    "application/json"),
            };
        }))
        {
            BaseAddress = new Uri("https://github.com/"),
        };
        var tokenClient = new GitHubOAuthTokenClient(client, CreateOAuthConfiguration());
        var startedAt = DateTime.UtcNow;

        var token = await tokenClient.RefreshAsync("old-refresh", CancellationToken.None);

        Assert.Equal("new-access", token.AccessToken);
        Assert.Equal("new-refresh", token.RefreshToken);
        Assert.Equal("read:user", token.Scopes);
        Assert.NotNull(token.AccessTokenExpiresAtUtc);
        Assert.NotNull(token.RefreshTokenExpiresAtUtc);
        Assert.InRange(
            (token.AccessTokenExpiresAtUtc.Value - startedAt).TotalSeconds,
            28800,
            28801);
        Assert.Contains("grant_type=refresh_token", formBody, StringComparison.Ordinal);
        Assert.Contains("refresh_token=old-refresh", formBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OAuthClient_requires_reauthorization_for_rejected_refresh_token()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"error\":\"bad_refresh_token\",\"error_description\":\"do not expose this\"}",
                    Encoding.UTF8,
                    "application/json"),
            }))
        {
            BaseAddress = new Uri("https://github.com/"),
        };
        var tokenClient = new GitHubOAuthTokenClient(client, CreateOAuthConfiguration());

        var exception = await Assert.ThrowsAsync<IntegrationTokenRefreshRejectedException>(
            () => tokenClient.RefreshAsync("expired-refresh", CancellationToken.None));

        Assert.DoesNotContain("do not expose this", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OAuthClient_uses_pkce_verifier_and_offline_access_scope()
    {
        string? formBody = null;
        using var client = new HttpClient(new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            formBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"access_token\":\"new-access\",\"token_type\":\"bearer\",\"scope\":\"read:user\"}",
                    Encoding.UTF8,
                    "application/json"),
            };
        }))
        {
            BaseAddress = new Uri("https://github.com/"),
        };
        var tokenClient = new GitHubOAuthTokenClient(client, CreateOAuthConfiguration());

        var url = tokenClient.CreateAuthorizationUrl("random-state", "challenge");
        var token = await tokenClient.ExchangeCodeAsync("authorization-code", "secret-verifier", CancellationToken.None);

        Assert.Contains("scope=read%3Auser%20offline_access", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge=challenge", url, StringComparison.Ordinal);
        Assert.Contains("code_verifier=secret-verifier", formBody, StringComparison.Ordinal);
        Assert.Equal("new-access", token.AccessToken);
        Assert.Null(token.RefreshToken);
        Assert.Null(token.AccessTokenExpiresAtUtc);
    }

    private static IConfiguration CreateOAuthConfiguration()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Integrations:GitHub:ClientId"] = "client-id",
                ["Integrations:GitHub:ClientSecret"] = "client-secret",
                ["Integrations:GitHub:RedirectUri"] = "http://localhost:8080/api/v1/integrations/github/callback",
            })
            .Build();
    }

    private static AesIntegrationCredentialProtector CreateProtector(string key)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IntegrationCredentials:EncryptionKey"] = key,
            })
            .Build();
        return new AesIntegrationCredentialProtector(configuration);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this((request, _) => Task.FromResult(respond(request)))
        {
        }

        public StubHttpMessageHandler(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        {
            _respond = respond;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return _respond(request, cancellationToken);
        }
    }
}
