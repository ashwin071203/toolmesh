using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class GitHubKnowledgeSourceConnector(HttpClient httpClient) : IKnowledgeSourceConnector
{
    private const int MaximumTextCharacters = 10 * 1024 * 1024;
    private const int MaximumEncodedCharacters = 14 * 1024 * 1024;

    public string Provider => nameof(IntegrationProvider.GitHub);

    public async Task<KnowledgeSourceContent> ReadAsync(
        string providerSourceId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var (owner, repository) = ParseRepositoryId(providerSourceId);
        using var repositoryResponse = await SendAsync(
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}",
            accessToken,
            cancellationToken);
        using var repositoryDocument = await JsonDocument.ParseAsync(
            await repositoryResponse.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var root = repositoryDocument.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !string.Equals(ReadString(root, "visibility"), "public", StringComparison.OrdinalIgnoreCase))
        {
            throw new KnowledgeValidationException("Only public GitHub repositories can be synchronized.");
        }

        var repositoryName = ReadString(root, "full_name") ?? $"{owner}/{repository}";
        var sourceUri = $"https://github.com/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}";
        var description = ReadString(root, "description");
        var modifiedAt = ReadDate(root, "pushed_at");
        var text = new StringBuilder()
            .Append("Repository: ")
            .AppendLine(repositoryName);
        if (!string.IsNullOrWhiteSpace(description))
        {
            text.Append("Description: ")
                .AppendLine(description);
        }

        using var readmeResponse = await SendAsync(
            $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repository)}/readme",
            accessToken,
            cancellationToken,
            allowNotFound: true);
        if (readmeResponse.StatusCode == HttpStatusCode.OK)
        {
            using var readmeDocument = await JsonDocument.ParseAsync(
                await readmeResponse.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var readmeRoot = readmeDocument.RootElement;
            if (!string.Equals(ReadString(readmeRoot, "encoding"), "base64", StringComparison.Ordinal) ||
                ReadString(readmeRoot, "content") is not { } encodedContent)
            {
                throw new HttpRequestException("GitHub returned an unsupported README representation.");
            }

            if (encodedContent.Length > MaximumEncodedCharacters)
            {
                throw new KnowledgeValidationException("The GitHub README exceeds the supported text size.");
            }

            string readme;
            try
            {
                readme = Encoding.UTF8.GetString(Convert.FromBase64String(encodedContent));
            }
            catch (FormatException exception)
            {
                throw new JsonException("GitHub returned an invalid README encoding.", exception);
            }
            if (text.Length + readme.Length > MaximumTextCharacters)
            {
                throw new KnowledgeValidationException("The GitHub repository content exceeds the supported text size.");
            }

            text.AppendLine().Append(readme);
        }

        return new KnowledgeSourceContent(
            providerSourceId.Trim(),
            repositoryName,
            sourceUri,
            modifiedAt,
            text.ToString());
    }

    private async Task<HttpResponseMessage> SendAsync(
        string relativePath,
        string accessToken,
        CancellationToken cancellationToken,
        bool allowNotFound = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, relativePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode || allowNotFound && response.StatusCode == HttpStatusCode.NotFound)
        {
            return response;
        }

        var statusCode = response.StatusCode;
        var rateLimitExceeded = statusCode == HttpStatusCode.Forbidden &&
            response.Headers.TryGetValues("X-RateLimit-Remaining", out var remainingValues) &&
            remainingValues.Contains("0", StringComparer.Ordinal);
        response.Dispose();

        if (rateLimitExceeded || statusCode == HttpStatusCode.TooManyRequests ||
            (int)statusCode >= 500)
        {
            throw new HttpRequestException(
                "GitHub source synchronization is temporarily unavailable.",
                null,
                rateLimitExceeded ? HttpStatusCode.TooManyRequests : statusCode);
        }

        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new KnowledgeSourceAccessRevokedException(
                "GitHub no longer grants access to this repository. The source has been disabled.");
        }

        throw new KnowledgeValidationException(
            $"GitHub rejected the source request with HTTP {(int)statusCode}.");
    }

    private static (string Owner, string Repository) ParseRepositoryId(string value)
    {
        var parts = value.Trim().Split('/');
        if (parts.Length != 2 || parts.Any(part =>
                string.IsNullOrWhiteSpace(part) ||
                part is "." or ".." ||
                part.Any(character =>
                    !char.IsAsciiLetterOrDigit(character) &&
                    character is not '-' and not '_' and not '.')))
        {
            throw new KnowledgeValidationException(
                "A GitHub source ID must use the owner/repository format.");
        }

        return (parts[0], parts[1]);
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static DateTime? ReadDate(JsonElement element, string propertyName) =>
        DateTime.TryParse(
            ReadString(element, propertyName),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var value)
            ? value
            : null;
}
