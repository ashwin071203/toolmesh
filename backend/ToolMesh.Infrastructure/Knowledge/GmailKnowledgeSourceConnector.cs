using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed partial class GmailKnowledgeSourceConnector(IHttpClientFactory httpClientFactory)
    : IKnowledgeSourceConnector
{
    private const int MaximumTextCharacters = 10 * 1024 * 1024;
    private const int MaximumEncodedCharacters = 14 * 1024 * 1024;

    public string Provider => nameof(IntegrationProvider.Gmail);

    private const string FindMessageIdGuidance =
        "In Gmail, open the email, choose More (⋮) → Show original, and copy the value shown next to " +
        "\"Message ID\" (it looks like <CAAbc123@mail.gmail.com>).";

    public bool ResolvesSourceIdOnRegistration => true;

    /// <summary>
    /// Accepts what a person can actually find in Gmail and resolves it to the Gmail API
    /// message ID that synchronization reads:
    /// <list type="bullet">
    /// <item>the RFC 822 Message-ID header from "Show original" (recommended; works for
    /// received and sent mail), looked up with the <c>rfc822msgid:</c> search operator;</item>
    /// <item>a Gmail API message ID (hexadecimal);</item>
    /// <item>a legacy <c>msg-f:</c> permmsgid, whose decimal value is the API ID in hex.</item>
    /// </list>
    /// Every candidate is confirmed against the connected mailbox before it is accepted.
    /// </summary>
    public async Task<string> ResolveSourceIdAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var input = providerSourceId.Trim().Trim('"', '\'');
        if (input.StartsWith("rfc822msgid:", StringComparison.OrdinalIgnoreCase))
        {
            input = input["rfc822msgid:".Length..].Trim();
        }

        if (input.StartsWith("msg-a:", StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith("permmsgid=", StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            throw new KnowledgeValidationException(
                "That value is a Gmail web reference, not a message ID Gmail's API can look up. " +
                FindMessageIdGuidance);
        }

        using var client = httpClientFactory.CreateClient("GoogleApi");
        if (input.Contains('@', StringComparison.Ordinal))
        {
            var rfc822MessageId = input.Trim('<', '>', ' ');
            if (rfc822MessageId.Length is 0 or > 900 || rfc822MessageId.Any(char.IsWhiteSpace))
            {
                throw new KnowledgeValidationException("The Message-ID is invalid. " + FindMessageIdGuidance);
            }

            using var search = new HttpRequestMessage(
                HttpMethod.Get,
                "gmail/v1/users/me/messages?maxResults=2&includeSpamTrash=true&q=" +
                Uri.EscapeDataString($"rfc822msgid:<{rfc822MessageId}>"));
            search.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var searchResponse = await client.SendAsync(search, cancellationToken);
            await EnsureLookupSuccessAsync(searchResponse, cancellationToken);
            using var results = await JsonDocument.ParseAsync(
                await searchResponse.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            if (results.RootElement.ValueKind == JsonValueKind.Object &&
                results.RootElement.TryGetProperty("messages", out var messages) &&
                messages.ValueKind == JsonValueKind.Array &&
                messages.GetArrayLength() > 0 &&
                ReadString(messages[0], "id") is { Length: > 0 } apiId &&
                ApiMessageIdRegex().IsMatch(apiId))
            {
                return apiId;
            }

            throw new KnowledgeValidationException(
                "No email with that Message-ID was found in the connected Gmail account. Check that you copied " +
                "the whole value and that the email is in the same Google account you connected.");
        }

        string candidate;
        var legacy = LegacyPermanentIdRegex().Match(input);
        if (legacy.Success)
        {
            if (!ulong.TryParse(legacy.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                throw new KnowledgeValidationException("The Gmail message reference is invalid. " + FindMessageIdGuidance);
            }

            candidate = number.ToString("x", CultureInfo.InvariantCulture);
        }
        else if (ApiMessageIdRegex().IsMatch(input))
        {
            candidate = input;
        }
        else
        {
            throw new KnowledgeValidationException("That is not a Gmail message ID. " + FindMessageIdGuidance);
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"gmail/v1/users/me/messages/{Uri.EscapeDataString(candidate)}?format=minimal");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            throw new KnowledgeValidationException(
                "No email with that ID was found in the connected Gmail account. " + FindMessageIdGuidance);
        }

        await EnsureLookupSuccessAsync(response, cancellationToken);
        return candidate;
    }

    private static async Task EnsureLookupSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new IntegrationCredentialRequiresReauthorizationException(
                "Gmail denied read access for the connected account. Reconnect Gmail in the Integration hub, " +
                "ticking the permission to read your email, then register the message again.");
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
        {
            throw new HttpRequestException(
                "Gmail is temporarily unavailable.",
                null,
                response.StatusCode);
        }

        await Task.CompletedTask;
        throw new KnowledgeValidationException(
            $"Gmail rejected the message lookup with HTTP {(int)response.StatusCode}.");
    }

    // Gmail API message IDs are lowercase hexadecimal (currently 16 characters).
    [GeneratedRegex("^[0-9a-f]{12,24}$", RegexOptions.CultureInvariant)]
    private static partial Regex ApiMessageIdRegex();

    // Older "Show original" links expose permmsgid=msg-f:<decimal>, which is the API ID in hex.
    [GeneratedRegex("^(?:msg-f:)?([0-9]{15,20})$", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyPermanentIdRegex();

    public async Task<KnowledgeSourceContent> ReadAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var messageId = providerSourceId.Trim();
        if (messageId.Length > 256 ||
            messageId.Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not '-' and not '_'))
        {
            throw new KnowledgeValidationException("The Gmail message ID is invalid.");
        }

        using var client = httpClientFactory.CreateClient("GoogleApi");
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"gmail/v1/users/me/messages/{Uri.EscapeDataString(messageId)}?format=full");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !string.Equals(ReadString(root, "id"), messageId, StringComparison.Ordinal) ||
            !root.TryGetProperty("payload", out var payload) ||
            payload.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Gmail returned an invalid message response.");
        }

        var subject = ReadHeader(payload, "Subject");
        var from = ReadHeader(payload, "From");
        var internalDate = ReadString(root, "internalDate");
        DateTime? modifiedAt = null;
        if (long.TryParse(
            internalDate,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var milliseconds))
        {
            try
            {
                modifiedAt = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime;
            }
            catch (ArgumentOutOfRangeException exception)
            {
                throw new JsonException("Gmail returned an invalid message timestamp.", exception);
            }
        }

        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(subject))
        {
            AppendLine($"Subject: {subject}", text);
        }
        if (!string.IsNullOrWhiteSpace(from))
        {
            AppendLine($"From: {from}", text);
        }
        if (modifiedAt is not null)
        {
            AppendLine($"Date: {modifiedAt:O}", text);
        }

        var headerLength = text.Length;
        AppendPlainText(payload, text);
        if (text.Length == headerLength)
        {
            // Many notifications and newsletters are HTML-only.
            AppendHtmlAsText(payload, text);
        }

        if (text.Length == headerLength && ReadString(root, "snippet") is { Length: > 0 } snippet)
        {
            AppendLine(snippet, text);
        }

        var name = string.IsNullOrWhiteSpace(subject) ? "Gmail message" : subject;
        return new KnowledgeSourceContent(
            messageId,
            name,
            $"https://mail.google.com/mail/u/0/#all/{Uri.EscapeDataString(messageId)}",
            modifiedAt,
            text.ToString());
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var statusCode = response.StatusCode;
        if (statusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            // A missing message is a content problem (deleted, or a mistyped ID), not a
            // revoked grant; keep the source active so it can be corrected and re-synced.
            throw new KnowledgeValidationException(
                "This email was not found in the connected Gmail account. It may have been deleted, " +
                "or the ID is wrong. Register the email again using its Message-ID.");
        }

        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new KnowledgeSourceAccessRevokedException(
                "Gmail no longer grants access to this message. The source has been disabled.");
        }

        if (statusCode == HttpStatusCode.TooManyRequests || (int)statusCode >= 500)
        {
            throw new HttpRequestException(
                "Gmail source synchronization is temporarily unavailable.",
                null,
                statusCode);
        }

        throw new KnowledgeValidationException(
            $"Gmail rejected the source request with HTTP {(int)statusCode}.");
    }

    private static string? ReadHeader(JsonElement payload, string headerName)
    {
        if (!payload.TryGetProperty("headers", out var headers) ||
            headers.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var header in headers.EnumerateArray())
        {
            if (string.Equals(ReadString(header, "name"), headerName, StringComparison.OrdinalIgnoreCase))
            {
                return ReadString(header, "value");
            }
        }

        return null;
    }

    private static void AppendPlainText(JsonElement part, StringBuilder text)
    {
        if (part.TryGetProperty("mimeType", out var mimeType) &&
            mimeType.ValueKind == JsonValueKind.String &&
            string.Equals(mimeType.GetString(), "text/plain", StringComparison.OrdinalIgnoreCase) &&
            part.TryGetProperty("body", out var body) &&
            body.ValueKind == JsonValueKind.Object &&
            ReadString(body, "data") is { Length: > 0 } encoded)
        {
            if (encoded.Length > MaximumEncodedCharacters)
            {
                throw new KnowledgeValidationException("The Gmail message exceeds the supported text size.");
            }

            var bytes = DecodeBase64Url(encoded);
            var value = Encoding.UTF8.GetString(bytes);
            AppendLine(value, text);
        }

        if (part.TryGetProperty("parts", out var children) &&
            children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
            {
                if (child.ValueKind == JsonValueKind.Object)
                {
                    AppendPlainText(child, text);
                }
            }
        }
    }

    private static void AppendHtmlAsText(JsonElement part, StringBuilder text)
    {
        if (part.TryGetProperty("mimeType", out var mimeType) &&
            mimeType.ValueKind == JsonValueKind.String &&
            string.Equals(mimeType.GetString(), "text/html", StringComparison.OrdinalIgnoreCase) &&
            part.TryGetProperty("body", out var body) &&
            body.ValueKind == JsonValueKind.Object &&
            ReadString(body, "data") is { Length: > 0 } encoded)
        {
            if (encoded.Length > MaximumEncodedCharacters)
            {
                throw new KnowledgeValidationException("The Gmail message exceeds the supported text size.");
            }

            var html = Encoding.UTF8.GetString(DecodeBase64Url(encoded));
            html = HtmlNonContentRegex().Replace(html, " ");
            html = HtmlBreakRegex().Replace(html, "\n");
            html = HtmlTagRegex().Replace(html, " ");
            html = WebUtility.HtmlDecode(html);
            html = HorizontalWhitespaceRegex().Replace(html, " ");
            html = BlankLinesRegex().Replace(html, "\n\n").Trim();
            if (html.Length > 0)
            {
                AppendLine(html, text);
            }
        }

        if (part.TryGetProperty("parts", out var children) &&
            children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
            {
                if (child.ValueKind == JsonValueKind.Object)
                {
                    AppendHtmlAsText(child, text);
                }
            }
        }
    }

    [GeneratedRegex(@"<(script|style|head)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlNonContentRegex();

    [GeneratedRegex(@"<\s*(br|/p|/div|/tr|/li|/h[1-6])\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlBreakRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"[ \t ]+", RegexOptions.CultureInvariant)]
    private static partial Regex HorizontalWhitespaceRegex();

    [GeneratedRegex(@"\s*\n\s*\n\s*", RegexOptions.CultureInvariant)]
    private static partial Regex BlankLinesRegex();

    private static byte[] DecodeBase64Url(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        normalized = normalized.PadRight(normalized.Length + ((4 - normalized.Length % 4) % 4), '=');
        try
        {
            return Convert.FromBase64String(normalized);
        }
        catch (FormatException exception)
        {
            throw new JsonException("Gmail returned an invalid message body.", exception);
        }
    }

    private static void AppendLine(string value, StringBuilder text)
    {
        if (text.Length + value.Length > MaximumTextCharacters)
        {
            throw new KnowledgeValidationException("The Gmail message exceeds the supported text size.");
        }

        text.AppendLine(value);
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
