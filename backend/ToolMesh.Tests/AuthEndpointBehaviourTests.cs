using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ToolMesh.Tests;

/// <summary>
/// HTTP-level behaviour of the auth endpoints. Each test builds its own host so
/// rate-limit counters never leak between tests.
/// </summary>
public sealed class AuthEndpointBehaviourTests
{
    private static HttpClient CreateClient() =>
        new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseContentRoot(AppContext.BaseDirectory))
            .CreateClient();

    [Fact]
    public async Task Register_rejects_a_short_password_with_a_readable_validation_error()
    {
        using var client = CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            firstName = "Asha",
            lastName = "Kumar",
            email = "asha@example.com",
            password = "short",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var passwordErrors = body.RootElement.GetProperty("errors").GetProperty("Password");
        Assert.Equal("Password must be at least 8 characters.", passwordErrors[0].GetString());
    }

    [Fact]
    public async Task Login_rejects_an_invalid_email_before_reaching_the_database()
    {
        using var client = CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "not-an-email",
            password = "anything",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Session_refreshes_do_not_consume_the_sign_in_attempt_budget()
    {
        using var client = CreateClient();

        // Page loads refresh the session repeatedly; previously these shared the
        // 12-per-minute credential limit and locked users out of signing in.
        for (var i = 0; i < 20; i++)
        {
            var refresh = await client.PostAsync("/api/v1/auth/refresh", content: null);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, refresh.StatusCode);
        }

        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "bad", password = "x" });

        Assert.NotEqual(HttpStatusCode.TooManyRequests, login.StatusCode);
    }

    [Fact]
    public async Task Repeated_sign_in_attempts_are_limited_with_a_readable_message()
    {
        using var client = CreateClient();
        HttpResponseMessage? last = null;

        for (var i = 0; i < 13; i++)
        {
            last = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = "bad", password = "x" });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        Assert.True(last.Headers.Contains("Retry-After"));
        using var body = JsonDocument.Parse(await last.Content.ReadAsStringAsync());
        Assert.Contains("Too many attempts", body.RootElement.GetProperty("title").GetString(), StringComparison.Ordinal);
    }
}
