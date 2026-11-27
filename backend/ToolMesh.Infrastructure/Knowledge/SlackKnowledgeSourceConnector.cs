using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class SlackKnowledgeSourceConnector(HttpClient httpClient) : IKnowledgeSourceConnector
{
    private const int PageSize = 100;
    private const int MaximumPages = 50;
    private const int MaximumMessages = PageSize * MaximumPages;
    private const int MaximumTextCharacters = 10 * 1024 * 1024;

    public string Provider => nameof(IntegrationProvider.Slack);

    public async Task<KnowledgeSourceContent> ReadAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var channelId = providerSourceId.Trim();
        if (channelId.Length is < 2 or > 256 ||
            channelId[0] != 'C' ||
            channelId.Any(character => !char.IsAsciiLetterOrDigit(character)))
        {
            throw new KnowledgeValidationException(
                "A Slack source ID must be a public channel ID beginning with C.");
        }

        using var channelResponse = await SendAsync(
            $"api/conversations.info?channel={Uri.EscapeDataString(channelId)}",
            accessToken,
            cancellationToken);
        using var channelDocument = await JsonDocument.ParseAsync(
            await channelResponse.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var channelRoot = channelDocument.RootElement;
        EnsureSlackSuccess(channelRoot);
        var channel = channelRoot.TryGetProperty("channel", out var channelValue) &&
                      channelValue.ValueKind == JsonValueKind.Object
            ? channelValue
            : throw new JsonException("Slack returned invalid channel metadata.");
        if (!string.Equals(ReadString(channel, "id"), channelId, StringComparison.Ordinal))
        {
            throw new JsonException("Slack returned a different channel than the one requested.");
        }
        if (!TryReadBoolean(channel, "is_private", out var isPrivate))
        {
            throw new JsonException("Slack did not identify the channel visibility.");
        }
        if (isPrivate)
        {
            throw new KnowledgeValidationException(
                "Slack synchronization currently supports public channels only.");
        }
        if (!TryReadBoolean(channel, "is_member", out var isMember) || !isMember)
        {
            throw new KnowledgeSourceAccessRevokedException(
                "The connected Slack user must join this public channel before it can be synchronized.");
        }

        var messages = await ReadMessagesAsync(channelId, accessToken, cancellationToken);
        var text = new StringBuilder();
        DateTime? modifiedAt = null;
        foreach (var message in messages.OrderBy(message => message.Timestamp))
        {
            if (message.ModifiedAtUtc is { } messageModifiedAt &&
                (modifiedAt is null || messageModifiedAt > modifiedAt))
            {
                modifiedAt = messageModifiedAt;
            }

            var timestamp = message.Timestamp?.ToString("O", CultureInfo.InvariantCulture) ?? "Unknown time";
            AppendLine($"[{timestamp}] {message.User}: {message.Text}", text);
        }

        var channelName = ReadString(channel, "name");
        if (string.IsNullOrWhiteSpace(channelName))
        {
            channelName = channelId;
        }

        return new KnowledgeSourceContent(
            channelId,
            $"Slack #{channelName}",
            $"https://slack.com/app_redirect?channel={Uri.EscapeDataString(channelId)}",
            modifiedAt,
            text.ToString());
    }

    private async Task<List<SlackMessage>> ReadMessagesAsync(
        string channelId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var messages = new List<SlackMessage>();
        var textLength = 0;
        string? cursor = null;
        for (var page = 0; page < MaximumPages; page++)
        {
            var path = $"api/conversations.history?channel={Uri.EscapeDataString(channelId)}&limit={PageSize}";
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                path += $"&cursor={Uri.EscapeDataString(cursor)}";
            }

            using var response = await SendAsync(path, accessToken, cancellationToken);
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var root = document.RootElement;
            EnsureSlackSuccess(root);
            if (!root.TryGetProperty("messages", out var messageValues) ||
                messageValues.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("Slack returned an invalid channel history.");
            }

            foreach (var message in messageValues.EnumerateArray())
            {
                if (message.ValueKind != JsonValueKind.Object ||
                    ReadString(message, "text") is not { Length: > 0 } value)
                {
                    continue;
                }

                if (messages.Count >= MaximumMessages ||
                    textLength + value.Length > MaximumTextCharacters)
                {
                    throw new KnowledgeValidationException(
                        "The Slack channel history exceeds the supported synchronization size.");
                }

                var timestamp = ReadDate(ReadString(message, "ts"));
                var editedAt = message.TryGetProperty("edited", out var edited) &&
                               edited.ValueKind == JsonValueKind.Object
                    ? ReadDate(ReadString(edited, "ts"))
                    : null;
                messages.Add(new SlackMessage(
                    timestamp,
                    editedAt is { } editedValue && (timestamp is null || editedValue > timestamp)
                        ? editedAt
                        : timestamp,
                    ReadString(message, "user") ?? "Unknown user",
                    value));
                textLength += value.Length;
            }

            cursor = root.TryGetProperty("response_metadata", out var metadata) &&
                     metadata.ValueKind == JsonValueKind.Object
                ? ReadString(metadata, "next_cursor")
                : null;
            if (string.IsNullOrWhiteSpace(cursor))
            {
                break;
            }
        }

        return messages;
    }

    private async Task<HttpResponseMessage> SendAsync(
        string relativePath,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, relativePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var statusCode = response.StatusCode;
            response.Dispose();
            if (statusCode == HttpStatusCode.Unauthorized)
            {
                throw new IntegrationCredentialRequiresReauthorizationException(
                    "Slack rejected the connected account. Reauthorize it to resume synchronization.");
            }
            if (statusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            {
                throw new KnowledgeSourceAccessRevokedException(
                    "Slack no longer grants access to this channel. The source has been disabled.");
            }
            if (statusCode == HttpStatusCode.TooManyRequests || (int)statusCode >= 500)
            {
                throw new HttpRequestException(
                    "Slack source synchronization is temporarily unavailable.",
                    null,
                    statusCode);
            }

            throw new KnowledgeValidationException(
                $"Slack rejected the source request with HTTP {(int)statusCode}.");
        }

        return response;
    }

    private static void EnsureSlackSuccess(JsonElement root)
    {
        if (!root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
        {
            ThrowSlackError(ReadString(root, "error"));
        }
    }

    private static void ThrowSlackError(string? error)
    {
        switch (error)
        {
            case "ratelimited":
                throw new HttpRequestException(
                    "Slack source synchronization is temporarily rate limited.",
                    null,
                    HttpStatusCode.TooManyRequests);
            case "invalid_auth":
            case "not_authed":
            case "token_revoked":
            case "missing_scope":
                throw new IntegrationCredentialRequiresReauthorizationException(
                    "Slack requires reauthorization with channel read-only permissions.");
            case "channel_not_found":
            case "not_in_channel":
            case "account_inactive":
                throw new KnowledgeSourceAccessRevokedException(
                    "The connected Slack user no longer has access to this channel.");
            default:
                throw new HttpRequestException("Slack returned an unsuccessful API response.");
        }
    }

    private static void AppendLine(string value, StringBuilder text)
    {
        if (text.Length + value.Length + Environment.NewLine.Length > MaximumTextCharacters)
        {
            throw new KnowledgeValidationException(
                "The Slack channel history exceeds the supported synchronization size.");
        }

        text.AppendLine(value);
    }

    private static DateTime? ReadDate(string? value)
    {
        if (!decimal.TryParse(
            value,
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var seconds))
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000m)).UtcDateTime;
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or OverflowException)
        {
            throw new JsonException("Slack returned an invalid message timestamp.", exception);
        }
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static bool TryReadBoolean(JsonElement element, string propertyName, out bool value)
    {
        value = false;
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var property) ||
            property.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
        {
            return false;
        }

        value = property.ValueKind == JsonValueKind.True;
        return true;
    }

    private sealed record SlackMessage(
        DateTime? Timestamp,
        DateTime? ModifiedAtUtc,
        string User,
        string Text);
}
