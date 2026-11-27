using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class GitHubIntegrationConnector(HttpClient httpClient) : IIntegrationConnector
{
    public IntegrationProvider Provider => IntegrationProvider.GitHub;

    public async Task<IntegrationProviderCheck> CheckAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "user");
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
                "GitHub could not be reached to verify this connection.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var message = response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                    ? "GitHub rejected this connection. Reauthorize it to continue."
                    : $"GitHub could not verify this connection (HTTP {(int)response.StatusCode}).";

                return new IntegrationProviderCheck(false, null, null, null, message);
            }

            var account = await response.Content.ReadFromJsonAsync<GitHubUserResponse>(
                cancellationToken: cancellationToken);
            if (account is null || account.Id <= 0 || string.IsNullOrWhiteSpace(account.Login))
            {
                return new IntegrationProviderCheck(
                    false,
                    null,
                    null,
                    null,
                    "GitHub returned an invalid account response.");
            }

            var scopes = response.Headers.TryGetValues("X-OAuth-Scopes", out var scopeValues)
                ? string.Join(',', scopeValues)
                : null;

            return new IntegrationProviderCheck(
                true,
                account.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                account.Login,
                scopes,
                $"Connected to GitHub as {account.Login}.");
        }
    }

    private sealed record GitHubUserResponse(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("login")] string Login);
}
