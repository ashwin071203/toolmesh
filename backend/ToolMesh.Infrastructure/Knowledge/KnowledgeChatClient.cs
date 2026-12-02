using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;

namespace ToolMesh.Infrastructure.Knowledge;

/// <summary>
/// Sends a non-streaming chat request to the knowledge chat model. Knowledge:Chat:Protocol
/// selects "ollama" (native /api/chat, the local default) or "openai" (an OpenAI-compatible
/// /v1/chat/completions endpoint such as Groq). Transport errors propagate to the caller.
/// </summary>
internal static class KnowledgeChatClient
{
    public static async Task<string?> CompleteAsync(
        HttpClient httpClient,
        IConfiguration configuration,
        IEnumerable<(string Role, string Content)> messages,
        int maximumTokens,
        double? temperature,
        CancellationToken cancellationToken)
    {
        var model = configuration["Knowledge:Chat:Model"] ?? "llama3.2";
        var payloadMessages = messages
            .Select(message => new { role = message.Role, content = message.Content })
            .ToArray();

        if (IsOpenAiCompatible(configuration))
        {
            // Reasoning models spend completion tokens before the visible answer, so a
            // deployment can raise very small limits (such as a one-word verdict).
            var minimumTokens = configuration.GetValue<int>("Knowledge:Chat:MinimumMaxTokens");
            var reasoningEffort = configuration["Knowledge:Chat:ReasoningEffort"];
            var body = new Dictionary<string, object?>
            {
                ["model"] = model,
                ["messages"] = payloadMessages,
                ["max_tokens"] = Math.Max(maximumTokens, minimumTokens),
                ["stream"] = false,
            };
            if (temperature is not null)
            {
                body["temperature"] = temperature;
            }

            if (!string.IsNullOrWhiteSpace(reasoningEffort))
            {
                body["reasoning_effort"] = reasoningEffort;
            }

            using var response = await httpClient.PostAsJsonAsync(
                "v1/chat/completions",
                body,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<OpenAiChatResponse>(
                cancellationToken: cancellationToken);
            return result?.Choices?.FirstOrDefault()?.Message?.Content;
        }

        using (var response = await httpClient.PostAsJsonAsync(
                   "api/chat",
                   new
                   {
                       model,
                       messages = payloadMessages,
                       stream = false,
                       options = temperature is null
                           ? (object)new { num_predict = maximumTokens }
                           : new { num_predict = maximumTokens, temperature },
                   },
                   cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(
                cancellationToken: cancellationToken);
            return result?.Message?.Content;
        }
    }

    internal static bool IsOpenAiCompatible(IConfiguration configuration) =>
        string.Equals(configuration["Knowledge:Chat:Protocol"], "openai", StringComparison.OrdinalIgnoreCase);

    private sealed record OllamaChatResponse(ChatMessageContent? Message);

    private sealed record OpenAiChatResponse(IReadOnlyList<OpenAiChoice>? Choices);

    private sealed record OpenAiChoice(ChatMessageContent? Message);

    private sealed record ChatMessageContent(string? Content);
}
