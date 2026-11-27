using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ToolMesh.Application;
using ToolMesh.Infrastructure.Knowledge;

namespace ToolMesh.Tests;

public sealed class KnowledgeSourceConnectorTests
{
    [Fact]
    public async Task GitHub_connector_reads_public_repository_readme()
    {
        var readme = Convert.ToBase64String(Encoding.UTF8.GetBytes("# Runbook\nRestart the worker."));
        var handler = new QueueHttpMessageHandler(
            JsonResponse(
                """
                {
                  "visibility": "public",
                  "full_name": "toolmesh/operations",
                  "description": "Operations guidance",
                  "pushed_at": "2026-11-14T12:00:00Z"
                }
                """),
            JsonResponse(
                $$"""
                {
                  "encoding": "base64",
                  "content": "{{readme}}"
                }
                """));
        var connector = new GitHubKnowledgeSourceConnector(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") });

        var content = await connector.ReadAsync("toolmesh/operations", "github-token", CancellationToken.None);

        Assert.Equal("toolmesh/operations", content.RecordId);
        Assert.Equal("toolmesh/operations", content.Name);
        Assert.Contains("Restart the worker.", content.Text, StringComparison.Ordinal);
        Assert.Equal("https://github.com/toolmesh/operations", content.SourceUri);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("github-token", request.Authorization?.Parameter);
        });
    }

    [Fact]
    public async Task GitHub_connector_rejects_non_repository_ids_before_network_access()
    {
        var handler = new QueueHttpMessageHandler();
        var connector = new GitHubKnowledgeSourceConnector(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.github.com/") });

        await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            connector.ReadAsync("owner/../private", "github-token", CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Gmail_connector_extracts_headers_and_plain_text_body()
    {
        var body = Convert.ToBase64String(Encoding.UTF8.GetBytes("Deployment completed."))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var handler = new QueueHttpMessageHandler(
            JsonResponse(
                $$"""
                {
                  "id": "message_123",
                  "internalDate": "1794657600000",
                  "payload": {
                    "mimeType": "multipart/alternative",
                    "headers": [
                      { "name": "Subject", "value": "Release status" },
                      { "name": "From", "value": "ops@example.com" }
                    ],
                    "parts": [
                      {
                        "mimeType": "text/plain",
                        "body": { "data": "{{body}}" }
                      }
                    ]
                  }
                }
                """));
        var connector = new GmailKnowledgeSourceConnector(
            new FixedHttpClientFactory(handler, "https://www.googleapis.com/"));

        var content = await connector.ReadAsync("message_123", "google-token", CancellationToken.None);

        Assert.Equal("message_123", content.RecordId);
        Assert.Equal("Release status", content.Name);
        Assert.Contains("From: ops@example.com", content.Text, StringComparison.Ordinal);
        Assert.Contains("Deployment completed.", content.Text, StringComparison.Ordinal);
        Assert.Equal("google-token", Assert.Single(handler.Requests).Authorization?.Parameter);
    }

    [Theory]
    [InlineData("<CAJx9=abc+def@mail.gmail.com>")]
    [InlineData("CAJx9=abc+def@mail.gmail.com")]
    [InlineData("rfc822msgid:<CAJx9=abc+def@mail.gmail.com>")]
    public async Task Gmail_resolves_a_message_id_header_to_the_api_message_id(string input)
    {
        var handler = new QueueHttpMessageHandler(
            JsonResponse("""{"messages":[{"id":"18d3f2a9c0b1e4f2","threadId":"18d3f2a9c0b1e4f2"}],"resultSizeEstimate":1}"""));
        var connector = new GmailKnowledgeSourceConnector(new FixedHttpClientFactory(handler, "https://gmail.googleapis.com/"));

        var resolved = await connector.ResolveSourceIdAsync(input, "google-token", CancellationToken.None);

        Assert.Equal("18d3f2a9c0b1e4f2", resolved);
        var request = Assert.Single(handler.Requests);
        Assert.Contains(
            "q=" + Uri.EscapeDataString("rfc822msgid:<CAJx9=abc+def@mail.gmail.com>"),
            request.Path,
            StringComparison.Ordinal);
        Assert.Contains("includeSpamTrash=true", request.Path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gmail_reports_an_unknown_message_id_header_without_disabling_anything()
    {
        var handler = new QueueHttpMessageHandler(JsonResponse("""{"resultSizeEstimate":0}"""));
        var connector = new GmailKnowledgeSourceConnector(new FixedHttpClientFactory(handler, "https://gmail.googleapis.com/"));

        var exception = await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            connector.ResolveSourceIdAsync("<missing@mail.gmail.com>", "google-token", CancellationToken.None));

        Assert.Contains("No email with that Message-ID", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("msg-a:r-1215300978880230782")]
    [InlineData("permmsgid=msg-a:r-1215300978880230782")]
    [InlineData("https://mail.google.com/mail/u/0/#inbox/FMfcgzQXJ")]
    public async Task Gmail_rejects_web_references_with_guidance_and_no_api_call(string input)
    {
        var handler = new QueueHttpMessageHandler();
        var connector = new GmailKnowledgeSourceConnector(new FixedHttpClientFactory(handler, "https://gmail.googleapis.com/"));

        var exception = await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            connector.ResolveSourceIdAsync(input, "google-token", CancellationToken.None));

        Assert.Contains("Show original", exception.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Gmail_converts_a_legacy_msg_f_reference_and_confirms_it_exists()
    {
        var handler = new QueueHttpMessageHandler(JsonResponse("""{"id":"18d3f2a9c0b1e4f2"}"""));
        var connector = new GmailKnowledgeSourceConnector(new FixedHttpClientFactory(handler, "https://gmail.googleapis.com/"));

        var resolved = await connector.ResolveSourceIdAsync(
            "msg-f:" + Convert.ToUInt64("18d3f2a9c0b1e4f2", 16),
            "google-token",
            CancellationToken.None);

        Assert.Equal("18d3f2a9c0b1e4f2", resolved);
        Assert.StartsWith(
            "/gmail/v1/users/me/messages/18d3f2a9c0b1e4f2?format=minimal",
            Assert.Single(handler.Requests).Path,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gmail_sync_treats_a_missing_message_as_a_content_error_not_a_revoked_grant()
    {
        var handler = new QueueHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        var connector = new GmailKnowledgeSourceConnector(new FixedHttpClientFactory(handler, "https://gmail.googleapis.com/"));

        var exception = await Assert.ThrowsAsync<KnowledgeValidationException>(() =>
            connector.ReadAsync("18d3f2a9c0b1e4f2", "google-token", CancellationToken.None));

        Assert.Contains("not found", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gmail_connector_reads_html_only_messages_as_text()
    {
        static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var html = Encode("<html><head><style>p{color:red}</style></head><body><p>Your order &amp; invoice</p><div>Total: 42</div></body></html>");
        var handler = new QueueHttpMessageHandler(JsonResponse(
            $$"""
            {
              "id": "18d3f2a9c0b1e4f2",
              "payload": {
                "mimeType": "text/html",
                "headers": [{ "name": "Subject", "value": "Order" }],
                "body": { "data": "{{html}}" }
              }
            }
            """));
        var connector = new GmailKnowledgeSourceConnector(new FixedHttpClientFactory(handler, "https://gmail.googleapis.com/"));

        var content = await connector.ReadAsync("18d3f2a9c0b1e4f2", "google-token", CancellationToken.None);

        Assert.Contains("Your order & invoice", content.Text, StringComparison.Ordinal);
        Assert.Contains("Total: 42", content.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("color:red", content.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<p>", content.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GoogleDrive_connector_exports_a_document_as_text()
    {
        var handler = new QueueHttpMessageHandler(
            JsonResponse(
                """
                {
                  "id": "file-123",
                  "name": "Runbook",
                  "mimeType": "application/vnd.google-apps.document",
                  "modifiedTime": "2026-11-14T12:00:00Z",
                  "webViewLink": "https://drive.google.com/document/d/file-123/edit"
                }
                """),
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("Restart the worker.", Encoding.UTF8, "text/plain"),
            });
        var connector = new GoogleDriveKnowledgeSourceConnector(
            new FixedHttpClientFactory(handler, "https://www.googleapis.com/"));

        var content = await connector.ReadAsync("file-123", "google-token", CancellationToken.None);

        Assert.Equal("file-123", content.RecordId);
        Assert.Equal("Runbook", content.Name);
        Assert.Equal("Restart the worker.", content.Text);
        Assert.Equal("https://drive.google.com/document/d/file-123/edit", content.SourceUri);
        Assert.Contains("mimeType=text%2Fplain", handler.Requests[1].Path, StringComparison.Ordinal);
        Assert.All(handler.Requests, request =>
            Assert.Equal("google-token", request.Authorization?.Parameter));
    }

    [Fact]
    public async Task Slack_connector_reads_member_public_channel_history()
    {
        var handler = new QueueHttpMessageHandler(
            JsonResponse(
                """
                {
                  "ok": true,
                  "channel": {
                    "id": "C0123456789",
                    "name": "operations",
                    "is_private": false,
                    "is_member": true
                  }
                }
                """),
            JsonResponse(
                """
                {
                  "ok": true,
                  "messages": [
                    {
                      "user": "U123",
                      "ts": "1794657600.000000",
                      "text": "Deployment completed."
                    }
                  ],
                  "response_metadata": { "next_cursor": "" }
                }
                """));
        var connector = new SlackKnowledgeSourceConnector(
            new HttpClient(handler) { BaseAddress = new Uri("https://slack.com/") });

        var content = await connector.ReadAsync("C0123456789", "slack-token", CancellationToken.None);

        Assert.Equal("C0123456789", content.RecordId);
        Assert.Equal("Slack #operations", content.Name);
        Assert.Contains("Deployment completed.", content.Text, StringComparison.Ordinal);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
            Assert.Equal("slack-token", request.Authorization?.Parameter));
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class QueueHttpMessageHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        public List<RequestInfo> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(new RequestInfo(
                request.Method,
                request.RequestUri?.PathAndQuery ?? string.Empty,
                request.Headers.Authorization));
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private sealed class FixedHttpClientFactory(HttpMessageHandler handler, string baseAddress)
        : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false)
            {
                BaseAddress = new Uri(baseAddress),
            };
    }

    private sealed record RequestInfo(
        HttpMethod Method,
        string Path,
        AuthenticationHeaderValue? Authorization);
}
