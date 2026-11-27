using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
// Credential endpoints use the strict "auth" limiter; session upkeep (refresh,
// profile, logout) uses "auth-session" so ordinary page loads cannot lock a
// user out of signing in.
[EnableRateLimiting("auth-session")]
public sealed class AuthController : ControllerBase
{
    private const string RefreshCookieName = "toolmesh.refresh";
    private readonly IAuthenticationService _authenticationService;
    private readonly JwtOptions _jwtOptions;
    private readonly IWebHostEnvironment _environment;

    public AuthController(
        IAuthenticationService authenticationService,
        JwtOptions jwtOptions,
        IWebHostEnvironment environment)
    {
        _authenticationService = authenticationService;
        _jwtOptions = jwtOptions;
        _environment = environment;
    }

    [AllowAnonymous]
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Register an account")]
    [EndpointDescription("Creates an account and establishes a browser session using an HttpOnly refresh cookie.")]
    public async Task<ActionResult<AuthSessionResponse>> Register(
        [FromBody] RegisterUserRequest request,
        CancellationToken cancellationToken)
    {
        AuthResultDto result;
        try
        {
            result = await _authenticationService.RegisterAsync(
                request,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "An account with this email already exists.",
                Detail = "Sign in instead, or use the password reset link if you have forgotten your password.",
            });
        }

        SetRefreshCookie(result.RefreshToken);
        return Ok(ToSessionResponse(result));
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Sign in")]
    [EndpointDescription("Authenticates an account and establishes a browser session using an HttpOnly refresh cookie.")]
    public async Task<ActionResult<AuthSessionResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _authenticationService.LoginAsync(
                request,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);
            SetRefreshCookie(result.RefreshToken);
            return Ok(ToSessionResponse(result));
        }
        catch (InvalidOperationException)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid email or password.",
            });
        }
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    [EndpointSummary("Refresh a browser session")]
    [EndpointDescription("Rotates the HttpOnly refresh cookie and returns a fresh access token.")]
    public async Task<ActionResult<AuthSessionResponse>> Refresh(CancellationToken cancellationToken)
    {
        var refreshToken = Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(refreshToken) && Request.ContentLength > 0)
        {
            var legacyRequest = await Request.ReadFromJsonAsync<RefreshRequest>(
                cancellationToken: cancellationToken);
            refreshToken = legacyRequest?.RefreshToken;
        }

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            ClearRefreshCookie();
            return Unauthorized();
        }

        try
        {
            var result = await _authenticationService.RefreshAsync(
                new RefreshRequest(refreshToken),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);
            SetRefreshCookie(result.RefreshToken);
            return Ok(ToSessionResponse(result));
        }
        catch (InvalidOperationException)
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "The refresh session is invalid or expired.",
            });
        }
    }

    [Authorize]
    [HttpPost("logout")]
    [EndpointSummary("Sign out")]
    [EndpointDescription("Revokes the refresh session and deletes the browser refresh cookie.")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var refreshToken = Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(refreshToken) && Request.ContentLength > 0)
        {
            var legacyRequest = await Request.ReadFromJsonAsync<RefreshRequest>(
                cancellationToken: cancellationToken);
            refreshToken = legacyRequest?.RefreshToken;
        }

        var userId = Guid.Parse(User.FindFirst("sub")?.Value ?? Guid.Empty.ToString());
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            await _authenticationService.SignOutAsync(userId, refreshToken, cancellationToken);
        }

        ClearRefreshCookie();
        return NoContent();
    }

    [Authorize]
    [HttpPost("email-verification")]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Send an email verification link")]
    [EndpointDescription("Sends a single-use verification link to the authenticated account's email address.")]
    public async Task<IActionResult> SendEmailVerification(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
        await _authenticationService.SendEmailVerificationAsync(userId, cancellationToken);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("email-verification/confirm")]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Verify an email address")]
    [EndpointDescription("Consumes a single-use email verification token.")]
    public async Task<IActionResult> VerifyEmail(
        [FromBody] VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await _authenticationService.VerifyEmailAsync(request.Token, cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The email verification link is invalid or expired.",
            });
        }
    }

    [AllowAnonymous]
    [HttpPost("password-reset")]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Request a password reset")]
    [EndpointDescription("Sends a single-use password reset link without revealing whether the email address exists.")]
    public async Task<IActionResult> RequestPasswordReset(
        [FromBody] RequestPasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        await _authenticationService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("password-reset/confirm")]
    [EnableRateLimiting("auth")]
    [EndpointSummary("Reset a password")]
    [EndpointDescription("Consumes a single-use password reset token, updates the password, and revokes active refresh sessions.")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await _authenticationService.ResetPasswordAsync(
                request.Token,
                request.NewPassword,
                cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The password reset link is invalid or expired.",
            });
        }
        catch (ArgumentException)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The new password does not meet the password requirements.",
            });
        }
    }

    [Authorize]
    [HttpGet("profile")]
    public async Task<ActionResult<UserProfileDto>> Profile(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
        var profile = await _authenticationService.GetProfileAsync(userId, cancellationToken);
        return Ok(profile);
    }

    [Authorize]
    [HttpPut("profile")]
    [EndpointSummary("Update the signed-in user's profile")]
    [EndpointDescription("Updates the user's first and last names without exposing or changing authentication credentials.")]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile(
        [FromBody] UpdateUserProfileRequest request,
        CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirst("sub")?.Value
            ?? throw new InvalidOperationException("User is not authenticated."));
        try
        {
            return Ok(await _authenticationService.UpdateProfileAsync(
                userId,
                request,
                cancellationToken));
        }
        catch (ArgumentException)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The profile names are invalid.",
                Detail = "First and last names must each contain 1 to 100 characters.",
            });
        }
    }

    private static AuthSessionResponse ToSessionResponse(AuthResultDto result)
    {
        return new AuthSessionResponse(
            result.AccessToken,
            new DateTimeOffset(DateTime.SpecifyKind(result.ExpiresAt, DateTimeKind.Utc)),
            result.User);
    }

    private void SetRefreshCookie(string refreshToken)
    {
        Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps || _environment.IsProduction(),
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Path = "/api/v1/auth",
            Expires = DateTimeOffset.UtcNow.AddDays(_jwtOptions.RefreshTokenDays),
        });
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps || _environment.IsProduction(),
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Path = "/api/v1/auth",
        });
    }
}
