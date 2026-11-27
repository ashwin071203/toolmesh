using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class NotionKnowledgeSourceConnector(HttpClient httpClient) : IKnowledgeSourceConnector
{
    private const int MaximumChildDepth = 5;
    private const int MaximumBlocks = 5000;
    private const int MaximumPageRequests = 100;
    private const int MaximumTextCharacters = 10 * 1024 * 1024;
    private const string NotionVersion = "2026-03-11";

    public string Provider => nameof(IntegrationProvider.Notion);

    public async Task<KnowledgeSourceContent> ReadAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(providerSourceId, out var pageId))
        {
            throw new KnowledgeValidationException("The Notion page ID is invalid.");
        }

        using var page = await SendAsync(
            $"v1/pages/{pageId:D}",
            accessToken,
            cancellationToken);
        using var pageDocument = await JsonDocument.ParseAsync(
            await page.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var pageRoot = pageDocument.RootElement;
        if (pageRoot.ValueKind != JsonValueKind.Object)
        {
            throw new HttpRequestException("Notion returned an invalid page response.");
        }

        var recordId = pageRoot.TryGetProperty("id", out var idElement)
            ? idElement.GetString()
            : null;
        if (!Guid.TryParse(recordId, out var normalizedId))
        {
            throw new HttpRequestException("Notion returned an invalid page identifier.");
        }

        var title = ReadTitle(pageRoot);
        var sourceUri = pageRoot.TryGetProperty("url", out var urlElement)
            ? urlElement.GetString()
            : null;
        if (!Uri.TryCreate(sourceUri, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !(uri.Host.Equals("notion.so", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".notion.so", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.Equals("notion.site", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".notion.site", StringComparison.OrdinalIgnoreCase)))
        {
            throw new HttpRequestException("Notion returned an invalid page URL.");
        }

        var modifiedAt = pageRoot.TryGetProperty("last_edited_time", out var editedElement) &&
                         DateTime.TryParse(
                             editedElement.GetString(),
                             System.Globalization.CultureInfo.InvariantCulture,
                             System.Globalization.DateTimeStyles.AssumeUniversal |
                             System.Globalization.DateTimeStyles.AdjustToUniversal,
                             out var parsedModifiedAt)
            ? parsedModifiedAt
            : (DateTime?)null;

        var text = new StringBuilder();
        await AppendChildrenAsync(
            normalizedId.ToString("D"),
            accessToken,
            text,
            0,
            new SourceReadContext(),
            cancellationToken);
        if (text.Length == 0)
        {
            text.Append(title);
        }

        return new KnowledgeSourceContent(
            normalizedId.ToString("D"),
            title,
            uri.AbsoluteUri,
            modifiedAt,
            text.ToString());
    }

    private async Task AppendChildrenAsync(
        string blockId,
        string accessToken,
        StringBuilder text,
        int depth,
        SourceReadContext context,
        CancellationToken cancellationToken)
    {
        if (depth > MaximumChildDepth)
        {
            return;
        }

        string? cursor = null;
        do
        {
            if (++context.PageRequests > MaximumPageRequests)
            {
                throw new KnowledgeValidationException("The Notion page is too large to synchronize.");
            }

            var path = $"v1/blocks/{Uri.EscapeDataString(blockId)}/children?page_size=100";
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                path += $"&start_cursor={Uri.EscapeDataString(cursor)}";
            }

            using var response = await SendAsync(path, accessToken, cancellationToken);
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("results", out var results) ||
                results.ValueKind != JsonValueKind.Array)
            {
                throw new HttpRequestException("Notion returned an invalid block collection.");
            }

            foreach (var block in results.EnumerateArray())
            {
                if (++context.BlocksRead > MaximumBlocks)
                {
                    throw new KnowledgeValidationException("The Notion page contains too many blocks to synchronize.");
                }

                var blockType = block.TryGetProperty("type", out var typeElement)
                    ? typeElement.GetString()
                    : null;
                if (!string.IsNullOrWhiteSpace(blockType) &&
                    block.ValueKind == JsonValueKind.Object &&
                    block.TryGetProperty(blockType, out var value))
                {
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        AppendRichText(value, text);
                    }

                    if (blockType == "child_page" &&
                        value.ValueKind == JsonValueKind.Object &&
                        value.TryGetProperty("title", out var childTitle) &&
                        childTitle.ValueKind == JsonValueKind.String)
                    {
                        AppendLine(childTitle.GetString(), text);
                    }
                }

                if (block.TryGetProperty("has_children", out var hasChildren) &&
                    hasChildren.ValueKind == JsonValueKind.True &&
                    block.TryGetProperty("id", out var childId))
                {
                    var childIdValue = childId.GetString();
                    if (!string.IsNullOrWhiteSpace(childIdValue))
                    {
                        await AppendChildrenAsync(
                            childIdValue,
                            accessToken,
                            text,
                            depth + 1,
                            context,
                            cancellationToken);
                    }
                }
            }

            cursor = root.TryGetProperty("has_more", out var hasMore) &&
                     hasMore.ValueKind == JsonValueKind.True &&
                     root.TryGetProperty("next_cursor", out var nextCursor)
                ? nextCursor.GetString()
                : null;
        }
        while (!string.IsNullOrWhiteSpace(cursor));
    }

    private async Task<HttpResponseMessage> SendAsync(
        string relativePath,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, relativePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("Notion-Version", NotionVersion);
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            response.Dispose();
            throw new KnowledgeSourceAccessRevokedException(
                "Notion no longer grants access to this page. The source has been disabled.");
        }

        var statusCode = response.StatusCode;
        response.Dispose();
        throw new HttpRequestException(
            $"Notion source synchronization failed with HTTP {(int)statusCode}.",
            null,
            statusCode);
    }

    private static string ReadTitle(JsonElement page)
    {
        if (page.TryGetProperty("properties", out var properties) &&
            properties.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in properties.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object &&
                    property.Value.TryGetProperty("title", out var title))
                {
                    var result = ReadRichText(title);
                    if (!string.IsNullOrWhiteSpace(result))
                    {
                        return result;
                    }
                }
            }
        }

        return "Notion page";
    }

    private static void AppendRichText(JsonElement value, StringBuilder text)
    {
        foreach (var propertyName in new[] { "rich_text", "title" })
        {
            if (value.TryGetProperty(propertyName, out var richText) &&
                richText.ValueKind == JsonValueKind.Array)
            {
                AppendLine(ReadRichText(richText), text);
                return;
            }
        }
    }

    private static string ReadRichText(JsonElement richText)
    {
        if (richText.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var result = new StringBuilder();
        foreach (var item in richText.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("plain_text", out var plainText) &&
                plainText.ValueKind == JsonValueKind.String)
            {
                result.Append(plainText.GetString());
            }
        }

        return result.ToString();
    }

    private static void AppendLine(string? value, StringBuilder text)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        if (text.Length + value.Length + Environment.NewLine.Length > MaximumTextCharacters)
        {
            throw new KnowledgeValidationException("The Notion page exceeds the supported text size.");
        }

        text.AppendLine(value);
    }

    private sealed class SourceReadContext
    {
        public int BlocksRead { get; set; }
        public int PageRequests { get; set; }
    }
}
