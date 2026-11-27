namespace ToolMesh.Application;

public sealed record RegisterUserRequest(
    string FirstName,
    string LastName,
    string Email,
    string Password);

public sealed record LoginRequest(
    string Email,
    string Password);

public sealed record RefreshRequest(
    string RefreshToken);

public sealed record UserProfileDto(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    bool IsEmailVerified,
    DateTime CreatedAt);

public sealed record UpdateUserProfileRequest(
    string FirstName,
    string LastName);

public sealed record AuthResultDto(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAt,
    UserProfileDto User);
