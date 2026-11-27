using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class GoogleIntegrationConnector(
    IHttpClientFactory httpClientFactory,
    IntegrationProvider provider) : IIntegrationConnector
{
    public IntegrationProvider Provider => provider;

    public async Task<IntegrationProviderCheck> CheckAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (provider is not IntegrationProvider.Gmail and not IntegrationProvider.GoogleDrive)
        {
            throw new InvalidOperationException("The Google connector was configured for an unsupported provider.");
        }

        var path = provider == IntegrationProvider.Gmail
            ? "gmail/v1/users/me/profile"
            : "drive/v3/about?fields=user(displayName,emailAddress,permissionId)";
        using var client = httpClientFactory.CreateClient("GoogleApi");
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return Unavailable(provider);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var reasons = await ReadGoogleErrorReasonsAsync(response, cancellationToken);
                var message = reasons.Overlaps(["SERVICE_DISABLED", "accessNotConfigured"])
                    ? $"The {ApiName(provider)} is not enabled in your Google Cloud project. Enable it under " +
                      "APIs & Services → Library, wait a minute, then connect again."
                    : reasons.Overlaps(["ACCESS_TOKEN_SCOPE_INSUFFICIENT", "insufficientPermissions"])
                        ? $"Google did not grant read access to {ProviderName(provider)}. Connect again and tick " +
                          "the permission checkbox on Google's consent screen before continuing."
                        : response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                            ? $"{ProviderName(provider)} rejected this connection. Reauthorize it to continue."
                            : $"{ProviderName(provider)} could not verify this connection (HTTP {(int)response.StatusCode}).";
                return new IntegrationProviderCheck(false, null, null, null, message);
            }

            try
            {
                if (provider == IntegrationProvider.Gmail)
                {
                    var profile = await response.Content.ReadFromJsonAsync<GmailProfile>(
                        cancellationToken: cancellationToken);
                    if (profile is null || string.IsNullOrWhiteSpace(profile.EmailAddress))
                    {
                        return InvalidResponse(provider);
                    }

                    return new IntegrationProviderCheck(
                        true,
                        profile.EmailAddress,
                        profile.EmailAddress,
                        "https://www.googleapis.com/auth/gmail.readonly",
                        $"Connected to Gmail as {profile.EmailAddress}.");
                }

                var about = await response.Content.ReadFromJsonAsync<DriveAbout>(
                    cancellationToken: cancellationToken);
                var accountId = about?.User?.PermissionId ?? about?.User?.EmailAddress;
                var accountName = about?.User?.EmailAddress ?? about?.User?.DisplayName;
                if (string.IsNullOrWhiteSpace(accountId) || string.IsNullOrWhiteSpace(accountName))
                {
                    return InvalidResponse(provider);
                }

                return new IntegrationProviderCheck(
                    true,
                    accountId,
                    accountName,
                    "https://www.googleapis.com/auth/drive.readonly",
                    $"Connected to Google Drive as {accountName}.");
            }
            catch (JsonException)
            {
                return InvalidResponse(provider);
            }
        }
    }

    // Google API errors carry machine-readable reasons (never credentials), for example
    // {"error":{"status":"PERMISSION_DENIED","errors":[{"reason":"accessNotConfigured"}],
    //  "details":[{"reason":"SERVICE_DISABLED"}]}}.
    private static async Task<HashSet<string>> ReadGoogleErrorReasonsAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var reasons = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            if (!document.RootElement.TryGetProperty("error", out var error) ||
                error.ValueKind != JsonValueKind.Object)
            {
                return reasons;
            }

            foreach (var listName in new[] { "errors", "details" })
            {
                if (error.TryGetProperty(listName, out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Object &&
                            item.TryGetProperty("reason", out var reason) &&
                            reason.ValueKind == JsonValueKind.String)
                        {
                            reasons.Add(reason.GetString()!);
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return reasons;
    }

    private static string ApiName(IntegrationProvider value) =>
        value == IntegrationProvider.Gmail ? "Gmail API" : "Google Drive API";

    private static IntegrationProviderCheck Unavailable(IntegrationProvider value) =>
        new(false, null, null, null, $"{ProviderName(value)} could not be reached to verify this connection.");

    private static IntegrationProviderCheck InvalidResponse(IntegrationProvider value) =>
        new(false, null, null, null, $"{ProviderName(value)} returned an invalid account response.");

    private static string ProviderName(IntegrationProvider value) =>
        value == IntegrationProvider.Gmail ? "Gmail" : "Google Drive";

    private sealed record GmailProfile(
        [property: JsonPropertyName("emailAddress")] string? EmailAddress);

    private sealed record DriveAbout(
        [property: JsonPropertyName("user")] DriveUser? User);

    private sealed record DriveUser(
        [property: JsonPropertyName("permissionId")] string? PermissionId,
        [property: JsonPropertyName("emailAddress")] string? EmailAddress,
        [property: JsonPropertyName("displayName")] string? DisplayName);
}
