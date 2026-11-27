using System.Net;
using System.Text;
using System.Text.Json;
using ToolMesh.Application;
using ToolMesh.Infrastructure.Knowledge;

namespace ToolMesh.Tests;

public sealed class SentenceTransformerEmbeddingGeneratorTests
{
    [Fact]
    public async Task GenerateAsync_asks_the_service_to_truncate_inputs_beyond_the_model_window()
    {
        JsonDocument? sent = null;
        var client = new HttpClient(new StubHandler(async request =>
        {
            sent = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var body = JsonSerializer.Serialize(new[] { new float[] { 0.1f, 0.2f, 0.3f } });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }))
        {
            BaseAddress = new Uri("http://embeddings/"),
        };
        var generator = new SentenceTransformerEmbeddingGenerator(
            client,
            new KnowledgeEmbeddingOptions { Dimensions = 3 });

        var vectors = await generator.GenerateAsync([new string('x', 5_000)], CancellationToken.None);

        Assert.Single(vectors);
        Assert.NotNull(sent);
        Assert.True(sent!.RootElement.GetProperty("truncate").GetBoolean());
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request);
    }
}
