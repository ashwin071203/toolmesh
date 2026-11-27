using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class NotionIntegrationConnector(HttpClient httpClient) : IIntegrationConnector
{
    public IntegrationProvider Provider => IntegrationProvider.Notion;

    public async Task<IntegrationProviderCheck> CheckAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "v1/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("Notion-Version", "2026-03-11");

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return new IntegrationProviderCheck(
                false,
                null,
                null,
                null,
                "Notion could not be reached to verify this connection.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                return new IntegrationProviderCheck(
                    false,
                    null,
                    null,
                    null,
                    response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                        ? "Notion rejected this connection. Reauthorize it to continue."
                        : $"Notion could not verify this connection (HTTP {(int)response.StatusCode}).");
            }

            NotionUser? user;
            try
            {
                user = await response.Content.ReadFromJsonAsync<NotionUser>(
                    cancellationToken: cancellationToken);
            }
            catch (JsonException)
            {
                return InvalidResponse();
            }

            if (user is null || string.IsNullOrWhiteSpace(user.Id))
            {
                return InvalidResponse();
            }

            return new IntegrationProviderCheck(
                true,
                user.Id,
                null,
                null,
                "Connected to Notion.");
        }
    }

    private static IntegrationProviderCheck InvalidResponse() =>
        new(false, null, null, null, "Notion returned an invalid account response.");

    private sealed record NotionUser(
        [property: JsonPropertyName("id")] string? Id);
}
