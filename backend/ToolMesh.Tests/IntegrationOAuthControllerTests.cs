using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ToolMesh.API.Controllers;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Tests;

public sealed class IntegrationOAuthControllerTests
{
    [Fact]
    public async Task Callback_rejects_non_https_redirect_even_for_loopback_hosts()
    {
        var controller = CreateController("ftp://localhost/");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            controller.Callback("unsupported", null, null, null, CancellationToken.None));
    }

    [Fact]
    public async Task Callback_allows_http_loopback_redirect_for_local_development()
    {
        var controller = CreateController("http://localhost:5173/");

        var result = await controller.Callback("unsupported", null, null, null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.StartsWith(
            "http://localhost:5173/integrations?integration=unsupported&status=failed",
            redirect.Url,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_returns_to_the_integration_hub_with_the_failure_reason()
    {
        var controller = CreateController(
            "http://localhost:5173/",
            new IntegrationOAuthException("The Gmail API is not enabled in your Google Cloud project."));

        var result = await controller.Callback("gmail", "code", "state", null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectResult>(result);
        var uri = new Uri(redirect.Url);
        Assert.Equal("/integrations", uri.AbsolutePath);
        Assert.Contains("integration=Gmail&status=failed", uri.Query, StringComparison.Ordinal);
        Assert.Contains(
            "message=The%20Gmail%20API%20is%20not%20enabled",
            uri.Query,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_turns_unexpected_errors_into_a_failed_redirect()
    {
        var controller = CreateController("http://localhost:5173/", new HttpRequestException("network down"));

        var result = await controller.Callback("googledrive", "code", "state", null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Contains("integration=GoogleDrive&status=failed", redirect.Url, StringComparison.Ordinal);
        Assert.DoesNotContain("network down", redirect.Url, StringComparison.Ordinal);
    }

    private static IntegrationOAuthController CreateController(string frontendCallbackUri, Exception? failure = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Integrations:FrontendCallbackUri"] = frontendCallbackUri,
            })
            .Build();

        return new IntegrationOAuthController(
            new StubIntegrationOAuthService(failure),
            configuration,
            NullLogger<IntegrationOAuthController>.Instance);
    }

    private sealed class StubIntegrationOAuthService(Exception? failure) : IIntegrationOAuthService
    {
        public IReadOnlyList<IntegrationProviderCatalogDto> GetCatalog() => [];

        public Task<string> CreateAuthorizationUrlAsync(
            Guid userId,
            Guid workspaceId,
            IntegrationProvider provider,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task CompleteAuthorizationAsync(
            IntegrationProvider provider,
            string code,
            string state,
            CancellationToken cancellationToken) =>
            throw failure ?? new NotSupportedException();
    }
}
