namespace ToolMesh.Application.Interfaces;

public interface IAuthenticationService
{
    Task<AuthResultDto> RegisterAsync(RegisterUserRequest request, string? ipAddress, CancellationToken cancellationToken);
    Task<AuthResultDto> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken cancellationToken);
    Task<AuthResultDto> RefreshAsync(RefreshRequest request, string? ipAddress, CancellationToken cancellationToken);
    Task SignOutAsync(Guid userId, string refreshToken, CancellationToken cancellationToken);
    Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken cancellationToken);
    Task<UserProfileDto> UpdateProfileAsync(
        Guid userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken);
    Task SendEmailVerificationAsync(Guid userId, CancellationToken cancellationToken);
    Task VerifyEmailAsync(string token, CancellationToken cancellationToken);
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken);
    Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellationToken);
}
