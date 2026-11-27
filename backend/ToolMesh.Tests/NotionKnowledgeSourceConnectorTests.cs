using System.Net;
using System.Text;
using ToolMesh.Application;
using ToolMesh.Infrastructure.Knowledge;

namespace ToolMesh.Tests;

public sealed class NotionKnowledgeSourceConnectorTests
{
    [Fact]
    public async Task ReadAsync_returns_page_metadata_and_plain_text_blocks()
    {
        var pageId = Guid.NewGuid();
        var handler = new QueueHttpMessageHandler(
            JsonResponse(
                $$"""
                {
                  "id": "{{pageId:D}}",
                  "url": "https://www.notion.so/{{pageId:N}}",
                  "last_edited_time": "2026-11-14T12:00:00.000Z",
                  "properties": {
                    "Name": {
                      "title": [{ "plain_text": "On-call runbook" }]
                    }
                  }
                }
                """),
            JsonResponse(
                """
                {
                  "results": [
                    {
                      "id": "block-1",
                      "type": "paragraph",
                      "paragraph": {
                        "rich_text": [{ "plain_text": "Escalate after 10 minutes." }]
                      },
                      "has_children": false
                    }
                  ],
                  "has_more": false,
                  "next_cursor": null
                }
                """));
        var connector = new NotionKnowledgeSourceConnector(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/") });

        var content = await connector.ReadAsync(pageId.ToString("D"), "notion-token", CancellationToken.None);

        Assert.Equal(pageId.ToString("D"), content.RecordId);
        Assert.Equal("On-call runbook", content.Name);
        Assert.Equal("Escalate after 10 minutes." + Environment.NewLine, content.Text);
        Assert.Equal("https://www.notion.so/" + pageId.ToString("N"), content.SourceUri);
        Assert.NotNull(content.ProviderModifiedAtUtc);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal("Bearer", request.Authorization?.Scheme);
            Assert.Equal("notion-token", request.Authorization?.Parameter);
            Assert.Equal("2026-03-11", request.NotionVersion);
        });
    }

    [Fact]
    public async Task ReadAsync_treats_provider_access_revocation_as_inactive_source()
    {
        var handler = new QueueHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.Forbidden));
        var connector = new NotionKnowledgeSourceConnector(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.notion.com/") });

        await Assert.ThrowsAsync<KnowledgeSourceAccessRevokedException>(() =>
            connector.ReadAsync(Guid.NewGuid().ToString("D"), "notion-token", CancellationToken.None));
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class QueueHttpMessageHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        public List<(System.Net.Http.Headers.AuthenticationHeaderValue? Authorization, string? NotionVersion)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            request.Headers.TryGetValues("Notion-Version", out var versionValues);
            Requests.Add((request.Headers.Authorization, versionValues?.SingleOrDefault()));
            return Task.FromResult(_responses.Dequeue());
        }
    }
}
