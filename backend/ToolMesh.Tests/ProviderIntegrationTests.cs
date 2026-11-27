using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;
using ToolMesh.Infrastructure.Integrations;

namespace ToolMesh.Tests;

public sealed class ProviderIntegrationTests
{
    [Fact]
    public async Task GoogleOAuthProvider_uses_pkce_offline_access_and_preserves_provider_scope()
    {
        string? formBody = null;
        using var client = new HttpClient(new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            formBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse(
                "{\"access_token\":\"google-access\",\"refresh_token\":\"google-refresh\",\"expires_in\":3600,\"token_type\":\"Bearer\",\"scope\":\"openid email https://www.googleapis.com/auth/gmail.readonly\"}");
        }))
        {
            BaseAddress = new Uri("https://oauth2.googleapis.com/"),
        };
        var provider = new GoogleOAuthProvider(client, CreateGoogleConfiguration());

        var authorizationUrl = provider.CreateAuthorizationUrl(
            IntegrationProvider.Gmail,
            "state-value",
            "challenge-value");
        var token = await provider.ExchangeCodeAsync(
            IntegrationProvider.Gmail,
            "authorization-code",
            "verifier-value",
            CancellationToken.None);

        Assert.Contains("access_type=offline", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("gmail.readonly", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("code_challenge=challenge-value", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("code_verifier=verifier-value", formBody, StringComparison.Ordinal);
        Assert.Equal("google-access", token.AccessToken);
        Assert.Equal("google-refresh", token.RefreshToken);
        Assert.Equal(
            "openid email https://www.googleapis.com/auth/gmail.readonly",
            token.Scopes);
    }

    [Fact]
    public async Task GoogleOAuthProvider_refreshes_access_without_discarding_absent_rotated_token()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            JsonResponse("{\"access_token\":\"google-new-access\",\"expires_in\":3600,\"token_type\":\"Bearer\"}")))
        {
            BaseAddress = new Uri("https://oauth2.googleapis.com/"),
        };
        var provider = new GoogleOAuthProvider(client, CreateGoogleConfiguration());

        var token = await provider.RefreshAsync(
            IntegrationProvider.GoogleDrive,
            "existing-refresh",
            CancellationToken.None);

        Assert.Equal("google-new-access", token.AccessToken);
        Assert.Null(token.RefreshToken);
        Assert.Equal(IntegrationProvider.Gmail, provider.Providers.First());
        Assert.Contains(IntegrationProvider.GoogleDrive, provider.Providers);
    }

    [Fact]
    public async Task SlackOAuthProvider_exchanges_and_rotates_tokens_using_pkce()
    {
        var requests = new List<(string? Body, string? Authorization)>();
        using var client = new HttpClient(new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            requests.Add((body, request.Headers.Authorization?.ToString()));
            return requests.Count == 1
                ? JsonResponse(
                    "{\"ok\":true,\"access_token\":\"slack-access\",\"refresh_token\":\"slack-refresh\",\"expires_in\":43200,\"scope\":\"users:read\",\"team\":{\"id\":\"T123\",\"name\":\"ToolMesh\"}}")
                : JsonResponse(
                    "{\"ok\":true,\"access_token\":\"slack-new-access\",\"refresh_token\":\"slack-new-refresh\",\"expires_in\":43200,\"scope\":\"users:read\"}");
        }))
        {
            BaseAddress = new Uri("https://slack.com/"),
        };
        var provider = new SlackOAuthProvider(client, CreateSlackConfiguration());

        var authorizationUrl = provider.CreateAuthorizationUrl(
            IntegrationProvider.Slack,
            "state-value",
            "challenge-value");
        var connected = await provider.ExchangeCodeAsync(
            IntegrationProvider.Slack,
            "authorization-code",
            "verifier-value",
            CancellationToken.None);
        var refreshed = await provider.RefreshAsync(
            IntegrationProvider.Slack,
            connected.RefreshToken!,
            CancellationToken.None);

        Assert.Contains("code_challenge_method=S256", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("users%3Aread", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("code_verifier=verifier-value", requests[0].Body, StringComparison.Ordinal);
        Assert.StartsWith("Basic ", requests[0].Authorization, StringComparison.Ordinal);
        Assert.Equal("T123", connected.ExternalAccountId);
        Assert.Equal("ToolMesh", connected.AccountName);
        Assert.Equal("slack-new-access", refreshed.AccessToken);
        Assert.Equal("slack-new-refresh", refreshed.RefreshToken);
    }

    [Fact]
    public async Task NotionOAuthProvider_uses_documented_basic_auth_and_workspace_identity()
    {
        string? requestBody = null;
        string? authorization = null;
        using var client = new HttpClient(new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            authorization = request.Headers.Authorization?.ToString();
            return JsonResponse(
                "{\"access_token\":\"notion-access\",\"refresh_token\":\"notion-refresh\",\"token_type\":\"bearer\",\"bot_id\":\"bot-123\",\"workspace_id\":\"workspace-123\",\"workspace_name\":\"ToolMesh\"}");
        }))
        {
            BaseAddress = new Uri("https://api.notion.com/"),
        };
        var provider = new NotionOAuthProvider(client, CreateNotionConfiguration());

        var authorizationUrl = provider.CreateAuthorizationUrl(
            IntegrationProvider.Notion,
            "state-value",
            null);
        var token = await provider.ExchangeCodeAsync(
            IntegrationProvider.Notion,
            "authorization-code",
            null,
            CancellationToken.None);

        Assert.Contains("owner=user", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("redirect_uri=", authorizationUrl, StringComparison.Ordinal);
        Assert.DoesNotContain("code_challenge", authorizationUrl, StringComparison.Ordinal);
        Assert.Contains("\"grant_type\":\"authorization_code\"", requestBody, StringComparison.Ordinal);
        Assert.StartsWith("Basic ", authorization, StringComparison.Ordinal);
        Assert.Equal("bot-123", token.ExternalAccountId);
        Assert.Equal("ToolMesh", token.AccountName);
    }

    [Fact]
    public async Task Provider_connectors_validate_accounts()
    {
        var googleFactory = new StubHttpClientFactory(() =>
            new HttpClient(new StubHttpMessageHandler(request =>
            {
                var response = request.RequestUri!.AbsolutePath.Contains("gmail/", StringComparison.Ordinal)
                    ? JsonResponse("{\"emailAddress\":\"person@example.com\"}")
                    : JsonResponse(
                        "{\"user\":{\"permissionId\":\"drive-user-1\",\"emailAddress\":\"person@example.com\",\"displayName\":\"Person\"}}");
                return response;
            }))
            {
                BaseAddress = new Uri("https://www.googleapis.com/"),
            });
        var gmail = await new GoogleIntegrationConnector(googleFactory, IntegrationProvider.Gmail)
            .CheckAsync("gmail-token", CancellationToken.None);
        var drive = await new GoogleIntegrationConnector(googleFactory, IntegrationProvider.GoogleDrive)
            .CheckAsync("drive-token", CancellationToken.None);

        using var slackClient = new HttpClient(new StubHttpMessageHandler(_ =>
            JsonResponse("{\"ok\":true,\"team\":\"ToolMesh\",\"team_id\":\"T123\",\"user\":\"bot\",\"user_id\":\"U123\"}")))
        {
            BaseAddress = new Uri("https://slack.com/"),
        };
        var slack = await new SlackIntegrationConnector(slackClient)
            .CheckAsync("slack-token", CancellationToken.None);

        using var notionClient = new HttpClient(new StubHttpMessageHandler(_ =>
            JsonResponse("{\"id\":\"bot-123\",\"object\":\"user\",\"name\":\"ToolMesh bot\"}")))
        {
            BaseAddress = new Uri("https://api.notion.com/"),
        };
        var notion = await new NotionIntegrationConnector(notionClient)
            .CheckAsync("notion-token", CancellationToken.None);

        Assert.Equal("person@example.com", gmail.ExternalAccountId);
        Assert.Equal("drive-user-1", drive.ExternalAccountId);
        Assert.Equal("T123", slack.ExternalAccountId);
        Assert.Equal("bot-123", notion.ExternalAccountId);
        Assert.True(gmail.IsConnected);
        Assert.True(drive.IsConnected);
        Assert.True(slack.IsConnected);
        Assert.True(notion.IsConnected);
    }

    [Theory]
    [InlineData(IntegrationProvider.Gmail, "{\"error\":{\"code\":403,\"status\":\"PERMISSION_DENIED\",\"errors\":[{\"reason\":\"accessNotConfigured\"}],\"details\":[{\"reason\":\"SERVICE_DISABLED\"}]}}", "Gmail API is not enabled")]
    [InlineData(IntegrationProvider.GoogleDrive, "{\"error\":{\"code\":403,\"status\":\"PERMISSION_DENIED\",\"details\":[{\"reason\":\"SERVICE_DISABLED\"}]}}", "Google Drive API is not enabled")]
    [InlineData(IntegrationProvider.Gmail, "{\"error\":{\"code\":403,\"status\":\"PERMISSION_DENIED\",\"details\":[{\"reason\":\"ACCESS_TOKEN_SCOPE_INSUFFICIENT\"}]}}", "tick the permission checkbox")]
    [InlineData(IntegrationProvider.GoogleDrive, "not json", "rejected this connection")]
    public async Task Google_connector_explains_why_google_refused_the_account_check(
        IntegrationProvider provider,
        string body,
        string expected)
    {
        var factory = new StubHttpClientFactory(() =>
            new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            }))
            {
                BaseAddress = new Uri("https://www.googleapis.com/"),
            });

        var check = await new GoogleIntegrationConnector(factory, provider)
            .CheckAsync("token", CancellationToken.None);

        Assert.False(check.IsConnected);
        Assert.Contains(expected, check.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("redirect_uri_mismatch", "Authorized redirect URIs")]
    [InlineData("invalid_client", "client ID or secret")]
    public async Task Google_token_exchange_reports_googles_error_code(string error, string expected)
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent($"{{\"error\":\"{error}\"}}", Encoding.UTF8, "application/json"),
        }))
        {
            BaseAddress = new Uri("https://oauth2.googleapis.com/"),
        };
        var provider = new GoogleOAuthProvider(client, CreateGoogleConfiguration());

        var exception = await Assert.ThrowsAsync<IntegrationOAuthException>(() =>
            provider.ExchangeCodeAsync(IntegrationProvider.Gmail, "code", "verifier", CancellationToken.None));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("google-secret", exception.Message, StringComparison.Ordinal);
    }

    private static IConfiguration CreateGoogleConfiguration() =>
        CreateConfiguration(new Dictionary<string, string?>
        {
            ["Integrations:Google:ClientId"] = "google-client",
            ["Integrations:Google:ClientSecret"] = "google-secret",
            ["Integrations:Gmail:RedirectUri"] = "http://localhost:8080/api/v1/integrations/gmail/callback",
            ["Integrations:GoogleDrive:RedirectUri"] = "http://localhost:8080/api/v1/integrations/googledrive/callback",
        });

    private static IConfiguration CreateSlackConfiguration() =>
        CreateConfiguration(new Dictionary<string, string?>
        {
            ["Integrations:Slack:ClientId"] = "slack-client",
            ["Integrations:Slack:ClientSecret"] = "slack-secret",
            ["Integrations:Slack:RedirectUri"] = "https://toolmesh.example.com/api/v1/integrations/slack/callback",
        });

    private static IConfiguration CreateNotionConfiguration() =>
        CreateConfiguration(new Dictionary<string, string?>
        {
            ["Integrations:Notion:ClientId"] = "notion-client",
            ["Integrations:Notion:ClientSecret"] = "notion-secret",
            ["Integrations:Notion:RedirectUri"] = "http://localhost:8080/api/v1/integrations/notion/callback",
        });

    private static IConfiguration CreateConfiguration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHttpClientFactory(Func<HttpClient> createClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => createClient();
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
            CancellationToken cancellationToken) =>
            _respond(request, cancellationToken);
    }
}
