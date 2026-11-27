using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class SlackIntegrationConnector(HttpClient httpClient) : IIntegrationConnector
{
    public IntegrationProvider Provider => IntegrationProvider.Slack;

    public async Task<IntegrationProviderCheck> CheckAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth.test")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>()),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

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
                "Slack could not be reached to verify this connection.");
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
                        ? "Slack rejected this connection. Reauthorize it to continue."
                        : $"Slack could not verify this connection (HTTP {(int)response.StatusCode}).");
            }

            SlackAuthTest? result;
            try
            {
                result = await response.Content.ReadFromJsonAsync<SlackAuthTest>(
                    cancellationToken: cancellationToken);
            }
            catch (JsonException)
            {
                return InvalidResponse();
            }

            if (result is null || !result.Ok ||
                string.IsNullOrWhiteSpace(result.TeamId) ||
                string.IsNullOrWhiteSpace(result.Team))
            {
                return new IntegrationProviderCheck(
                    false,
                    null,
                    null,
                    null,
                    result?.Error == "invalid_auth"
                        ? "Slack rejected this connection. Reauthorize it to continue."
                        : "Slack could not verify this connection.");
            }

            return new IntegrationProviderCheck(
                true,
                result.TeamId,
                result.Team,
                null,
                $"Connected to Slack workspace {result.Team}.");
        }
    }

    private static IntegrationProviderCheck InvalidResponse() =>
        new(false, null, null, null, "Slack returned an invalid account response.");

    private sealed record SlackAuthTest(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("team")] string? Team,
        [property: JsonPropertyName("team_id")] string? TeamId);
}
