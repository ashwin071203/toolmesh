using System.ComponentModel.DataAnnotations;

namespace ToolMesh.Application;

/// <summary>Confirms an email address using its one-time verification token.</summary>
public sealed record VerifyEmailRequest
{
    [Required, MinLength(32), MaxLength(200)]
    public required string Token { get; init; }
}

/// <summary>Requests a password reset without disclosing whether the email exists.</summary>
public sealed record RequestPasswordResetRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

/// <summary>Sets a new password using a one-time reset token.</summary>
public sealed record ResetPasswordRequest
{
    [Required, MinLength(32), MaxLength(200)]
    public required string Token { get; init; }

    [Required, MinLength(8), MaxLength(128)]
    public required string NewPassword { get; init; }
}

/// <summary>Represents an authenticated browser session without exposing its refresh token.</summary>
public sealed record AuthSessionResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    UserProfileDto User);
