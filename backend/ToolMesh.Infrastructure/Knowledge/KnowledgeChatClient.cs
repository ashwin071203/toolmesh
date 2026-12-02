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

            using var response = await PostWithRateLimitRetryAsync(
                httpClient,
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

    internal const int MaximumAttempts = 3;
    internal static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Hosted free tiers (for example Groq's tokens-per-minute limit) answer 429 when one
    /// knowledge answer's burst of calls (answer, retry, per-sentence checks) exceeds the
    /// window. Waiting for the advertised reset and retrying turns that into a short delay.
    /// </summary>
    internal static async Task<HttpResponseMessage> PostWithRateLimitRetryAsync(
        HttpClient httpClient,
        string path,
        object body,
        CancellationToken cancellationToken,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        delay ??= Task.Delay;
        for (var attempt = 1; ; attempt++)
        {
            var response = await httpClient.PostAsJsonAsync(path, body, cancellationToken);
            if (response.StatusCode != System.Net.HttpStatusCode.TooManyRequests || attempt >= MaximumAttempts)
            {
                return response;
            }

            var wait = GetRetryDelay(response, attempt);
            response.Dispose();
            await delay(wait, cancellationToken);
        }
    }

    internal static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        TimeSpan? advertised = response.Headers.RetryAfter?.Delta;
        if (advertised is null &&
            response.Headers.TryGetValues("x-ratelimit-reset-tokens", out var values) &&
            TryParseGroqDuration(values.FirstOrDefault(), out var reset))
        {
            advertised = reset;
        }

        var fallback = TimeSpan.FromSeconds(2 * attempt);
        var wait = advertised is { } value && value > TimeSpan.Zero ? value : fallback;
        // Small margin so the retry lands after the window has actually reset.
        wait += TimeSpan.FromMilliseconds(250);
        return wait > MaximumRetryDelay ? MaximumRetryDelay : wait;
    }

    /// <summary>Parses Groq reset durations such as "667ms", "7.66s" or "1m2.5s".</summary>
    internal static bool TryParseGroqDuration(string? value, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var matches = System.Text.RegularExpressions.Regex.Matches(
            value.Trim(),
            @"(\d+(?:\.\d+)?)(ms|h|m|s)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (matches.Count == 0 ||
            matches.Sum(match => match.Length) != value.Trim().Length)
        {
            return false;
        }

        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            var amount = double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            duration += match.Groups[2].Value switch
            {
                "ms" => TimeSpan.FromMilliseconds(amount),
                "s" => TimeSpan.FromSeconds(amount),
                "m" => TimeSpan.FromMinutes(amount),
                _ => TimeSpan.FromHours(amount),
            };
        }

        return true;
    }

    internal static bool IsOpenAiCompatible(IConfiguration configuration) =>
        string.Equals(configuration["Knowledge:Chat:Protocol"], "openai", StringComparison.OrdinalIgnoreCase);

    private sealed record OllamaChatResponse(ChatMessageContent? Message);

    private sealed record OpenAiChatResponse(IReadOnlyList<OpenAiChoice>? Choices);

    private sealed record OpenAiChoice(ChatMessageContent? Message);

    private sealed record ChatMessageContent(string? Content);
}
