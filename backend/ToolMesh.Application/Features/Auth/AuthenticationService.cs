using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using System.Text.Encodings.Web;

namespace ToolMesh.Application;

public sealed class AuthenticationService : IAuthenticationService
{
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IPasswordHasher _passwordHasher;
    private readonly JwtOptions _jwtOptions;
    private readonly AuthFlowOptions _authFlowOptions;
    private readonly IEmailSender _emailSender;

    public AuthenticationService(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IJwtTokenService jwtTokenService,
        IPasswordHasher passwordHasher,
        JwtOptions jwtOptions,
        AuthFlowOptions authFlowOptions,
        IEmailSender emailSender)
    {
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _jwtTokenService = jwtTokenService;
        _passwordHasher = passwordHasher;
        _jwtOptions = jwtOptions;
        _authFlowOptions = authFlowOptions;
        _emailSender = emailSender;

        if (_authFlowOptions.EmailVerificationTokenHours is < 1 or > 168 ||
            _authFlowOptions.PasswordResetTokenMinutes is < 1 or > 120 ||
            !Uri.TryCreate(_authFlowOptions.FrontendBaseUrl, UriKind.Absolute, out var frontendUri) ||
            frontendUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("Authentication email settings are invalid.");
        }
    }

    public async Task<AuthResultDto> RegisterAsync(RegisterUserRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        if (await _userRepository.GetByEmailAsync(email, cancellationToken) is not null)
        {
            throw new InvalidOperationException("A user with this email already exists.");
        }

        var user = new User
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = email,
            PasswordHash = _passwordHasher.Hash(request.Password),
            IsEmailVerified = false,
            UpdatedAt = DateTime.UtcNow
        };

        await _userRepository.AddAsync(user, cancellationToken);

        return await CreateSessionAsync(user, ipAddress, cancellationToken);
    }

    public async Task<AuthResultDto> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email.Trim(), cancellationToken)
            ?? throw new InvalidOperationException("Invalid email or password.");

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new InvalidOperationException("Invalid email or password.");
        }

        return await CreateSessionAsync(user, ipAddress, cancellationToken);
    }

    public async Task<AuthResultDto> RefreshAsync(RefreshRequest request, string? ipAddress, CancellationToken cancellationToken)
    {
        var tokenHash = _jwtTokenService.HashToken(request.RefreshToken);
        var refreshToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken)
            ?? throw new InvalidOperationException("The refresh token is invalid.");

        if (!refreshToken.IsActive)
        {
            throw new InvalidOperationException("The refresh token has expired or been revoked.");
        }

        var user = await _userRepository.GetByIdAsync(refreshToken.UserId, cancellationToken)
            ?? throw new InvalidOperationException("The user associated with this refresh token does not exist.");

        var now = DateTime.UtcNow;
        var replacementRawToken = _jwtTokenService.GenerateRefreshToken();
        var replacementTokenHash = _jwtTokenService.HashToken(replacementRawToken);

        var replacementToken = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = replacementTokenHash,
            ExpiresAt = now.AddDays(_jwtOptions.RefreshTokenDays),
            CreatedByIp = ipAddress,
        };

        refreshToken.RevokedByIp = ipAddress;
        if (!await _refreshTokenRepository.TryRotateAsync(
                refreshToken,
                replacementToken,
                now,
                cancellationToken))
        {
            throw new InvalidOperationException("The refresh token has expired or been revoked.");
        }

        var permissions = new[] { "workspace:read", "workspace:write" };
        var accessToken = _jwtTokenService.GenerateAccessToken(user, permissions);
        var expiresAt = now.AddMinutes(_jwtOptions.AccessTokenMinutes);

        return new AuthResultDto(
            accessToken,
            replacementRawToken,
            expiresAt,
            MapUser(user));
    }

    public async Task SignOutAsync(Guid userId, string refreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = _jwtTokenService.HashToken(refreshToken);
        var activeToken = await _refreshTokenRepository.GetByTokenHashAsync(tokenHash, cancellationToken);
        if (activeToken is null || activeToken.UserId != userId)
        {
            return;
        }

        activeToken.RevokedAt = DateTime.UtcNow;
        await _refreshTokenRepository.UpdateAsync(activeToken, cancellationToken);
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        return MapUser(user);
    }

    public async Task<UserProfileDto> UpdateProfileAsync(
        Guid userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken)
    {
        var firstName = request.FirstName?.Trim();
        var lastName = request.LastName?.Trim();
        if (string.IsNullOrWhiteSpace(firstName) ||
            firstName.Length > 100 ||
            string.IsNullOrWhiteSpace(lastName) ||
            lastName.Length > 100)
        {
            throw new ArgumentException("First and last names must contain 1 to 100 characters.");
        }

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");
        user.FirstName = firstName;
        user.LastName = lastName;
        user.UpdatedAt = DateTime.UtcNow;
        await _userRepository.UpdateAsync(user, cancellationToken);
        return MapUser(user);
    }

    public async Task SendEmailVerificationAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");
        if (user.IsEmailVerified)
        {
            return;
        }

        var rawToken = _jwtTokenService.GenerateRefreshToken();
        user.EmailVerificationTokenHash = _jwtTokenService.HashToken(rawToken);
        user.EmailVerificationTokenExpiresAtUtc =
            DateTime.UtcNow.AddHours(_authFlowOptions.EmailVerificationTokenHours);
        await _userRepository.UpdateAsync(user, cancellationToken);

        var verificationLink = BuildActionLink("verify-email", rawToken);
        var displayName = HtmlEncoder.Default.Encode($"{user.FirstName} {user.LastName}");
        var link = HtmlEncoder.Default.Encode(verificationLink);
        var body = $"<p>Hello {displayName},</p><p>Verify your ToolMesh email address:</p>" +
                   $"<p><a href=\"{link}\">Verify email</a></p>" +
                   $"<p>This link expires in {_authFlowOptions.EmailVerificationTokenHours} hours.</p>";
        await _emailSender.SendAsync(
            user.Email,
            "Verify your ToolMesh email address",
            body,
            cancellationToken);
    }

    public async Task VerifyEmailAsync(string token, CancellationToken cancellationToken)
    {
        var tokenHash = _jwtTokenService.HashToken(token);
        var user = await _userRepository.GetByEmailVerificationTokenHashAsync(tokenHash, cancellationToken);
        var now = DateTime.UtcNow;
        if (user is null ||
            user.IsEmailVerified ||
            user.EmailVerificationTokenExpiresAtUtc is null ||
            user.EmailVerificationTokenExpiresAtUtc <= now ||
            !await _userRepository.TryConsumeEmailVerificationTokenAsync(
                user.Id,
                tokenHash,
                now,
                cancellationToken))
        {
            throw new InvalidOperationException("The email verification token is invalid or expired.");
        }

        user.EmailVerificationTokenHash = null;
        user.EmailVerificationTokenExpiresAtUtc = null;
        user.IsEmailVerified = true;
        await _userRepository.UpdateAsync(user, cancellationToken);
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(email.Trim(), cancellationToken);
        if (user is null)
        {
            return;
        }

        var rawToken = _jwtTokenService.GenerateRefreshToken();
        user.PasswordResetTokenHash = _jwtTokenService.HashToken(rawToken);
        user.PasswordResetTokenExpiresAtUtc =
            DateTime.UtcNow.AddMinutes(_authFlowOptions.PasswordResetTokenMinutes);
        await _userRepository.UpdateAsync(user, cancellationToken);

        var resetLink = BuildActionLink("reset-password", rawToken);
        var link = HtmlEncoder.Default.Encode(resetLink);
        var body = $"<p>A password reset was requested for your ToolMesh account.</p>" +
                   $"<p><a href=\"{link}\">Reset password</a></p>" +
                   $"<p>This link expires in {_authFlowOptions.PasswordResetTokenMinutes} minutes. " +
                   "If you did not request this, you can ignore this email.</p>";
        await _emailSender.SendAsync(
            user.Email,
            "Reset your ToolMesh password",
            body,
            cancellationToken);
    }

    public async Task ResetPasswordAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken)
    {
        if (newPassword.Length is < 8 or > 128)
        {
            throw new ArgumentException("The new password must be between 8 and 128 characters.");
        }

        var tokenHash = _jwtTokenService.HashToken(token);
        var user = await _userRepository.GetByPasswordResetTokenHashAsync(tokenHash, cancellationToken);
        var now = DateTime.UtcNow;
        if (user is null ||
            user.PasswordResetTokenExpiresAtUtc is null ||
            user.PasswordResetTokenExpiresAtUtc <= now ||
            !await _userRepository.TryConsumePasswordResetTokenAsync(
                user.Id,
                tokenHash,
                now,
                cancellationToken))
        {
            throw new InvalidOperationException("The password reset token is invalid or expired.");
        }

        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAtUtc = null;
        user.PasswordHash = _passwordHasher.Hash(newPassword);
        await _userRepository.UpdateAsync(user, cancellationToken);

        var activeRefreshTokens = await _refreshTokenRepository.GetActiveForUserAsync(user.Id, cancellationToken);
        foreach (var refreshToken in activeRefreshTokens)
        {
            refreshToken.RevokedAt = now;
            await _refreshTokenRepository.UpdateAsync(refreshToken, cancellationToken);
        }
    }

    private string BuildActionLink(string action, string token)
    {
        return $"{_authFlowOptions.FrontendBaseUrl.TrimEnd('/')}/?{action}={Uri.EscapeDataString(token)}";
    }

    private async Task<AuthResultDto> CreateSessionAsync(User user, string? ipAddress, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var rawRefreshToken = _jwtTokenService.GenerateRefreshToken();
        var refreshTokenHash = _jwtTokenService.HashToken(rawRefreshToken);

        var refresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = now.AddDays(_jwtOptions.RefreshTokenDays),
            CreatedByIp = ipAddress,
        };

        await _refreshTokenRepository.AddAsync(refresh, cancellationToken);

        var permissions = new[] { "workspace:read", "workspace:write" };
        var accessToken = _jwtTokenService.GenerateAccessToken(user, permissions);
        var expiresAt = now.AddMinutes(_jwtOptions.AccessTokenMinutes);

        return new AuthResultDto(
            accessToken,
            rawRefreshToken,
            expiresAt,
            MapUser(user));
    }

    private static UserProfileDto MapUser(User user)
    {
        return new UserProfileDto(
            user.Id,
            user.FirstName,
            user.LastName,
            user.Email,
            user.IsEmailVerified,
            user.CreatedAt);
    }
}
