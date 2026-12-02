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

    [Fact]
    public async Task Rate_limited_chat_call_waits_for_the_advertised_reset_and_retries()
    {
        var calls = 0;
        var waits = new List<TimeSpan>();
        var client = new HttpClient(new StubHandler(_ =>
        {
            calls++;
            if (calls == 1)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.Add("x-ratelimit-reset-tokens", "667ms");
                return Task.FromResult(limited);
            }

            return Task.FromResult(Json("{}"));
        }))
        {
            BaseAddress = new Uri("https://api.groq.com/openai/"),
        };

        using var response = await KnowledgeChatClient.PostWithRateLimitRetryAsync(
            client,
            "v1/chat/completions",
            new { model = "m" },
            CancellationToken.None,
            (wait, _) =>
            {
                waits.Add(wait);
                return Task.CompletedTask;
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, calls);
        Assert.Equal(TimeSpan.FromMilliseconds(917), Assert.Single(waits));
    }

    [Fact]
    public async Task Persistent_rate_limit_stops_after_the_maximum_attempts()
    {
        var calls = 0;
        var client = new HttpClient(new StubHandler(_ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        }))
        {
            BaseAddress = new Uri("https://api.groq.com/openai/"),
        };

        using var response = await KnowledgeChatClient.PostWithRateLimitRetryAsync(
            client,
            "v1/chat/completions",
            new { model = "m" },
            CancellationToken.None,
            (_, _) => Task.CompletedTask);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(KnowledgeChatClient.MaximumAttempts, calls);
    }

    [Theory]
    [InlineData("667ms", 667)]
    [InlineData("7.66s", 7660)]
    [InlineData("1m2.5s", 62500)]
    public void Groq_reset_durations_are_parsed(string value, int expectedMilliseconds)
    {
        Assert.True(KnowledgeChatClient.TryParseGroqDuration(value, out var duration));
        Assert.Equal(expectedMilliseconds, (int)Math.Round(duration.TotalMilliseconds));
    }

    [Fact]
    public void Retry_delay_is_capped()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.Add("x-ratelimit-reset-tokens", "45s");

        Assert.Equal(KnowledgeChatClient.MaximumRetryDelay, KnowledgeChatClient.GetRetryDelay(response, 1));
    }

    [Theory]
    [InlineData("1: YES\n2: YES", true)]
    [InlineData("1: YES\n2: NO", false)]
    [InlineData("1: YES", false)]
    [InlineData("1. yes\n2) Yes", true)]
    [InlineData("1: YES\n1: NO\n2: YES", false)]
    [InlineData("YES", false)]
    public void Batch_verdict_requires_every_statement_to_be_yes(string verdict, bool expected)
    {
        Assert.Equal(expected, OllamaKnowledgeAnswerGenerator.AllStatementsSupported(verdict, 2));
    }

    [Fact]
    public async Task OpenAi_protocol_verifies_all_sentences_in_one_call()
    {
        var calls = 0;
        string? userPrompt = null;
        var handler = new StubHandler(async request =>
        {
            calls++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            userPrompt = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
            return Json("""{"choices":[{"message":{"content":"1: YES\n2: YES"}}]}""");
        });
        var generator = CreateAnswerGenerator(handler, protocol: "openai");

        var supported = await generator.VerifyEvidenceAsync(
            "What is QRious?",
            "QRious is an event networking app [C1]. Attendees scan one QR code [C2].",
            [Citation("C1", "QRious is a networking platform for live events."), Citation("C2", "Attendees scan the QR code.")],
            CancellationToken.None);

        Assert.True(supported);
        Assert.Equal(1, calls);
        Assert.Contains("1. (passages: C1) QRious is an event networking app.", userPrompt);
        Assert.Contains("[C2]\nAttendees scan the QR code.", userPrompt);
    }

    [Fact]
    public async Task OpenAi_protocol_batch_verification_fails_closed_on_uncited_sentence()
    {
        var calls = 0;
        var generator = CreateAnswerGenerator(
            new StubHandler(_ =>
            {
                calls++;
                return Task.FromResult(Json("""{"choices":[{"message":{"content":"1: YES\n2: YES"}}]}"""));
            }),
            protocol: "openai");

        var supported = await generator.VerifyEvidenceAsync(
            "What is QRious?",
            "QRious is an event networking app [C1]. It is very popular.",
            [Citation("C1", "QRious is a networking platform for live events.")],
            CancellationToken.None);

        Assert.False(supported);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Ollama_protocol_still_verifies_each_sentence_separately()
    {
        var calls = 0;
        var generator = CreateAnswerGenerator(
            new StubHandler(_ =>
            {
                calls++;
                return Task.FromResult(Json("""{"message":{"content":"YES"}}"""));
            }),
            protocol: null);

        var supported = await generator.VerifyEvidenceAsync(
            "What is QRious?",
            "QRious is an event networking app [C1]. Attendees scan one QR code [C2].",
            [Citation("C1", "QRious is a networking platform for live events."), Citation("C2", "Attendees scan the QR code.")],
            CancellationToken.None);

        Assert.True(supported);
        Assert.Equal(2, calls);
    }

    private static OllamaKnowledgeAnswerGenerator CreateAnswerGenerator(HttpMessageHandler handler, string? protocol)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Knowledge:Chat:Protocol"] = protocol,
                ["Knowledge:Chat:Model"] = "test-model",
            })
            .Build();
        return new OllamaKnowledgeAnswerGenerator(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.com/openai/") },
            configuration);
    }

    private static KnowledgeCitationDto Citation(string id, string excerpt) =>
        new(id, Guid.NewGuid(), "document", "source", "QRious README", 0, excerpt, null);

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request);
    }
}
