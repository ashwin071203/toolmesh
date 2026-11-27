using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class GoogleDriveKnowledgeSourceConnector(IHttpClientFactory httpClientFactory)
    : IKnowledgeSourceConnector
{
    private const int MaximumTextCharacters = 10 * 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, string> ExportMimeTypes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["application/vnd.google-apps.document"] = "text/plain",
            ["application/vnd.google-apps.spreadsheet"] = "text/csv",
            ["application/vnd.google-apps.presentation"] = "text/plain",
        };

    public string Provider => nameof(IntegrationProvider.GoogleDrive);

    public async Task<KnowledgeSourceContent> ReadAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var fileId = providerSourceId.Trim();
        if (fileId.Length > 256 ||
            fileId.Any(character =>
                !char.IsAsciiLetterOrDigit(character) &&
                character is not '-' and not '_'))
        {
            throw new KnowledgeValidationException("The Google Drive file ID is invalid.");
        }

        using var client = httpClientFactory.CreateClient("GoogleApi");
        using var metadataRequest = CreateRequest(
            HttpMethod.Get,
            $"drive/v3/files/{Uri.EscapeDataString(fileId)}?fields=id,name,mimeType,modifiedTime,webViewLink",
            accessToken);
        using var metadataResponse = await client.SendAsync(metadataRequest, cancellationToken);
        await EnsureSuccessAsync(metadataResponse, cancellationToken);
        using var metadataDocument = await JsonDocument.ParseAsync(
            await metadataResponse.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var metadata = metadataDocument.RootElement;
        if (metadata.ValueKind != JsonValueKind.Object ||
            !string.Equals(ReadString(metadata, "id"), fileId, StringComparison.Ordinal))
        {
            throw new JsonException("Google Drive returned invalid file metadata.");
        }

        var fileName = ReadString(metadata, "name");
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = "Google Drive file";
        }

        var mimeType = ReadString(metadata, "mimeType") ?? string.Empty;
        string contentPath;
        if (ExportMimeTypes.TryGetValue(mimeType, out var exportMimeType))
        {
            contentPath =
                $"drive/v3/files/{Uri.EscapeDataString(fileId)}/export?mimeType={Uri.EscapeDataString(exportMimeType)}";
        }
        else if (IsTextMimeType(mimeType))
        {
            contentPath = $"drive/v3/files/{Uri.EscapeDataString(fileId)}?alt=media";
        }
        else
        {
            throw new KnowledgeValidationException(
                "Google Drive synchronization supports Docs, Sheets, Slides, and text files.");
        }

        using var contentRequest = CreateRequest(HttpMethod.Get, contentPath, accessToken);
        using var contentResponse = await client.SendAsync(contentRequest, cancellationToken);
        await EnsureSuccessAsync(contentResponse, cancellationToken);
        var content = await ReadLimitedTextAsync(contentResponse, cancellationToken);
        var sourceUri = ReadDriveUri(metadata, fileId);
        var modifiedAt = DateTime.TryParse(
            ReadString(metadata, "modifiedTime"),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsedModifiedAt)
            ? parsedModifiedAt
            : (DateTime?)null;

        return new KnowledgeSourceContent(
            fileId,
            fileName,
            sourceUri,
            modifiedAt,
            content);
    }

    private static HttpRequestMessage CreateRequest(
        HttpMethod method,
        string relativePath,
        string accessToken)
    {
        var request = new HttpRequestMessage(method, relativePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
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
        if (statusCode == HttpStatusCode.Unauthorized)
        {
            throw new IntegrationCredentialRequiresReauthorizationException(
                "Google rejected the connected account. Reauthorize it to resume synchronization.");
        }

        if (statusCode == HttpStatusCode.Forbidden)
        {
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            if (error.Contains("insufficientAuthenticationScopes", StringComparison.OrdinalIgnoreCase))
            {
                throw new IntegrationCredentialRequiresReauthorizationException(
                    "Google Drive requires read-only file access. Reauthorize the Drive integration.");
            }

            throw new KnowledgeSourceAccessRevokedException(
                "Google Drive no longer grants access to this file. The source has been disabled.");
        }

        if (statusCode == HttpStatusCode.NotFound)
        {
            throw new KnowledgeSourceAccessRevokedException(
                "Google Drive no longer grants access to this file. The source has been disabled.");
        }

        if (statusCode == HttpStatusCode.TooManyRequests || (int)statusCode >= 500)
        {
            throw new HttpRequestException(
                "Google Drive source synchronization is temporarily unavailable.",
                null,
                statusCode);
        }

        throw new KnowledgeValidationException(
            $"Google Drive rejected the source request with HTTP {(int)statusCode}.");
    }

    private static async Task<string> ReadLimitedTextAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is > MaximumTextCharacters)
        {
            throw new KnowledgeValidationException(
                "The Google Drive file exceeds the supported text size.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (output.Length + read > MaximumTextCharacters)
            {
                throw new KnowledgeValidationException(
                    "The Google Drive file exceeds the supported text size.");
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static string ReadDriveUri(JsonElement metadata, string fileId)
    {
        var link = ReadString(metadata, "webViewLink");
        return Uri.TryCreate(link, UriKind.Absolute, out var uri) &&
               uri.Scheme == Uri.UriSchemeHttps &&
               uri.Host.Equals("drive.google.com", StringComparison.OrdinalIgnoreCase)
            ? uri.AbsoluteUri
            : $"https://drive.google.com/open?id={Uri.EscapeDataString(fileId)}";
    }

    private static bool IsTextMimeType(string mimeType) =>
        mimeType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
        mimeType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
        mimeType.Equals("application/xml", StringComparison.OrdinalIgnoreCase);

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
