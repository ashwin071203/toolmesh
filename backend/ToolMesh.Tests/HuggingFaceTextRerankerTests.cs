using System.Net;
using System.Text;
using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Infrastructure.Knowledge;

namespace ToolMesh.Tests;

public sealed class HuggingFaceTextRerankerTests
{
    [Fact]
    public async Task RerankAsync_posts_candidates_and_returns_them_by_score()
    {
        HttpRequestMessage? capturedRequest = null;
        using var client = new HttpClient(new StubHttpMessageHandler((request, _) =>
        {
            capturedRequest = request;
            return Task.FromResult(JsonResponse(
                """[{"index":1,"score":0.9},{"index":0,"score":0.1}]"""));
        }))
        {
            BaseAddress = new Uri("http://reranker/"),
        };
        var candidates = new KnowledgeSearchHit[]
        {
            new(Guid.NewGuid(), "First document", 0, "First excerpt"),
            new(Guid.NewGuid(), "Second document", 1, "Second excerpt"),
        };
        var reranker = new HuggingFaceTextReranker(client);

        var results = await reranker.RerankAsync(
            "access policy",
            candidates,
            limit: 1,
            CancellationToken.None);

        Assert.Equal(candidates[1], Assert.Single(results));
        Assert.NotNull(capturedRequest);
        Assert.Equal(HttpMethod.Post, capturedRequest.Method);
        Assert.Equal(new Uri("http://reranker/rerank"), capturedRequest.RequestUri);
        using var body = JsonDocument.Parse(await capturedRequest.Content!.ReadAsStringAsync());
        Assert.Equal("access policy", body.RootElement.GetProperty("query").GetString());
        Assert.False(body.RootElement.GetProperty("raw_scores").GetBoolean());
        Assert.Equal(
            new[] { "First document\nFirst excerpt", "Second document\nSecond excerpt" },
            body.RootElement.GetProperty("texts").EnumerateArray().Select(text => text.GetString()));
    }

    [Theory]
    [InlineData("""[{"index":0,"score":0.5},{"index":0,"score":0.4}]""")]
    [InlineData("""[{"index":0,"score":0.5},{"index":2,"score":0.4}]""")]
    [InlineData("""[{"index":0,"score":0.5}]""")]
    public async Task RerankAsync_rejects_incomplete_or_invalid_rankings(string responseBody)
    {
        using var client = CreateClient(JsonResponse(responseBody));
        var reranker = new HuggingFaceTextReranker(client);
        var candidates = GetCandidates();

        await Assert.ThrowsAsync<IOException>(() =>
            reranker.RerankAsync("access policy", candidates, 2, CancellationToken.None));
    }

    [Fact]
    public async Task RerankAsync_surfaces_remote_service_failures()
    {
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var reranker = new HuggingFaceTextReranker(client);

        await Assert.ThrowsAsync<IOException>(() =>
            reranker.RerankAsync("access policy", GetCandidates(), 1, CancellationToken.None));
    }

    private static KnowledgeSearchHit[] GetCandidates() =>
    [
        new(Guid.NewGuid(), "First", 0, "First excerpt"),
        new(Guid.NewGuid(), "Second", 1, "Second excerpt"),
    ];

    private static HttpClient CreateClient(HttpResponseMessage response) =>
        new(new StubHttpMessageHandler((_, _) => Task.FromResult(response)))
        {
            BaseAddress = new Uri("http://reranker/"),
        };

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
