using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application.Interfaces;
using ToolMesh.Infrastructure.Knowledge;

namespace ToolMesh.Tests;

public sealed class OllamaKnowledgeQueryPlannerTests
{
    [Fact]
    public async Task PlanRefinementsAsync_returns_bounded_queries_from_the_chat_response()
    {
        var responseBody =
            """{"message":{"content":"{\"queries\":[\"access approval policy\",\"role permissions\"]}"}}""";
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/chat", request.RequestUri?.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            });
        });
        var planner = CreatePlanner(handler);

        var refinements = await planner.PlanRefinementsAsync(
            "Who can approve access?",
            [new KnowledgeSearchHit(Guid.NewGuid(), "Access guide", 0, "Evidence excerpt.")],
            maximumQueries: 1,
            CancellationToken.None);

        Assert.Equal(new[] { "access approval policy" }, refinements);
    }

    [Fact]
    public async Task PlanRefinementsAsync_surfaces_invalid_model_json()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"message":{"content":"not-json"}}""",
                    Encoding.UTF8,
                    "application/json")
            }));
        var planner = CreatePlanner(handler);

        await Assert.ThrowsAsync<IOException>(() =>
            planner.PlanRefinementsAsync(
                "Who can approve access?",
                [],
                maximumQueries: 2,
                CancellationToken.None));
    }

    private static OllamaKnowledgeQueryPlanner CreatePlanner(HttpMessageHandler handler)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Knowledge:Chat:Model"] = "test-model"
            })
            .Build();
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost/")
        };
        return new OllamaKnowledgeQueryPlanner(httpClient, configuration);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            responseFactory(request, cancellationToken);
    }
}
