using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Infrastructure.Knowledge;

namespace ToolMesh.Tests;

/// <summary>Covers the hosted (non-local) knowledge protocols used by the free demo deployment.</summary>
public sealed class HostedKnowledgeProtocolTests
{
    [Fact]
    public async Task Cloudflare_embeddings_post_text_to_the_model_path_and_read_result_data()
    {
        HttpRequestMessage? sentRequest = null;
        JsonDocument? sentBody = null;
        var client = new HttpClient(new StubHandler(async request =>
        {
            sentRequest = request;
            sentBody = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            return Json("""{"success":true,"result":{"shape":[2,3],"data":[[0.1,0.2,0.3],[0.4,0.5,0.6]]}}""");
        }))
        {
            BaseAddress = new Uri("https://api.cloudflare.com/client/v4/accounts/abc/ai/run/"),
        };
        var generator = new SentenceTransformerEmbeddingGenerator(
            client,
            new KnowledgeEmbeddingOptions
            {
                ModelId = "@cf/baai/bge-small-en-v1.5",
                Dimensions = 3,
                Protocol = "cloudflare",
            });

        var vectors = await generator.GenerateAsync(["first", "second"], CancellationToken.None);

        Assert.Equal(2, vectors.Count);
        Assert.Equal(
            "https://api.cloudflare.com/client/v4/accounts/abc/ai/run/@cf/baai/bge-small-en-v1.5",
            sentRequest!.RequestUri!.ToString());
        Assert.Equal(
            new[] { "first", "second" },
            sentBody!.RootElement.GetProperty("text").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public async Task Cloudflare_embeddings_with_wrong_dimensions_are_rejected()
    {
        var client = new HttpClient(new StubHandler(_ =>
            Task.FromResult(Json("""{"result":{"data":[[0.1,0.2]]}}"""))))
        {
            BaseAddress = new Uri("https://api.cloudflare.com/client/v4/accounts/abc/ai/run/"),
        };
        var generator = new SentenceTransformerEmbeddingGenerator(
            client,
            new KnowledgeEmbeddingOptions { ModelId = "@cf/model", Dimensions = 3, Protocol = "cloudflare" });

        await Assert.ThrowsAsync<IOException>(() =>
            generator.GenerateAsync(["text"], CancellationToken.None));
    }

    [Fact]
    public async Task OpenAi_protocol_query_planner_uses_chat_completions_and_minimum_tokens()
    {
        JsonDocument? sentBody = null;
        string? path = null;
        var handler = new StubHandler(async request =>
        {
            path = request.RequestUri!.AbsolutePath;
            sentBody = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            return Json(
                """{"choices":[{"message":{"role":"assistant","content":"{\"queries\":[\"refined query\"]}"}}]}""");
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Knowledge:Chat:Protocol"] = "openai",
                ["Knowledge:Chat:Model"] = "openai/gpt-oss-20b",
                ["Knowledge:Chat:MinimumMaxTokens"] = "1024",
                ["Knowledge:Chat:ReasoningEffort"] = "low",
            })
            .Build();
        var planner = new OllamaKnowledgeQueryPlanner(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/") },
            configuration);

        var refinements = await planner.PlanRefinementsAsync(
            "Who approves access?",
            [new KnowledgeSearchHit(Guid.NewGuid(), "Guide", 0, "Excerpt.")],
            maximumQueries: 1,
            CancellationToken.None);

        Assert.Equal(new[] { "refined query" }, refinements);
        Assert.Equal("/openai/v1/chat/completions", path);
        Assert.Equal("openai/gpt-oss-20b", sentBody!.RootElement.GetProperty("model").GetString());
        Assert.Equal(1024, sentBody.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal("low", sentBody.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.Equal("system", sentBody.RootElement.GetProperty("messages")[0].GetProperty("role").GetString());
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request);
    }
}
