using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Tests;

public sealed class AuthAndWorkspaceServiceTests
{
    [Fact]
    public async Task RegisterAsync_creates_user_and_returns_access_token()
    {
        var userRepository = new InMemoryUserRepository();
        var refreshRepository = new InMemoryRefreshTokenRepository();
        var jwtTokenService = new StubJwtTokenService();
        var passwordHasher = new StubPasswordHasher();
        var emailSender = new InMemoryEmailSender();
        var service = new AuthenticationService(
            userRepository,
            refreshRepository,
            jwtTokenService,
            passwordHasher,
            new JwtOptions(),
            new AuthFlowOptions(),
            emailSender);

        var result = await service.RegisterAsync(
            new RegisterUserRequest("Ada", "Lovelace", "ada@example.com", "Password123!"),
            "127.0.0.1",
            CancellationToken.None);

        Assert.Equal("ada@example.com", result.User.Email);
        Assert.False(result.User.IsEmailVerified);
        Assert.StartsWith("access:", result.AccessToken);
        Assert.Single(refreshRepository.RefreshTokens);
        Assert.Equal("ada@example.com", userRepository.Users.Values.Single().Email);
    }

    [Fact]
    public async Task UpdateProfileAsync_changes_names_without_changing_verified_email()
    {
        var userRepository = new InMemoryUserRepository();
        var service = new AuthenticationService(
            userRepository,
            new InMemoryRefreshTokenRepository(),
            new StubJwtTokenService(),
            new StubPasswordHasher(),
            new JwtOptions(),
            new AuthFlowOptions(),
            new InMemoryEmailSender());
        var user = new User
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = "ada@example.com",
            PasswordHash = "password-hash",
            IsEmailVerified = true,
        };
        await userRepository.AddAsync(user, CancellationToken.None);

        var profile = await service.UpdateProfileAsync(
            user.Id,
            new UpdateUserProfileRequest("  Augusta ", "  King  "),
            CancellationToken.None);

        Assert.Equal("Augusta", profile.FirstName);
        Assert.Equal("King", profile.LastName);
        Assert.Equal("ada@example.com", profile.Email);
        Assert.True(profile.IsEmailVerified);
        Assert.Equal("password-hash", userRepository.Users[user.Id].PasswordHash);
    }

    [Fact]
    public async Task RefreshAsync_returns_raw_rotated_token_and_rejects_reuse()
    {
        var userRepository = new InMemoryUserRepository();
        var refreshRepository = new InMemoryRefreshTokenRepository();
        var jwtTokenService = new StubJwtTokenService();
        var emailSender = new InMemoryEmailSender();
        var service = new AuthenticationService(
            userRepository,
            refreshRepository,
            jwtTokenService,
            new StubPasswordHasher(),
            new JwtOptions { AccessTokenMinutes = 20, RefreshTokenDays = 30 },
            new AuthFlowOptions(),
            emailSender);
        var session = await service.RegisterAsync(
            new RegisterUserRequest("Ada", "Lovelace", "ada@example.com", "Password123!"),
            "127.0.0.1",
            CancellationToken.None);
        var originalToken = refreshRepository.RefreshTokens.Single();

        var rotated = await service.RefreshAsync(
            new RefreshRequest(session.RefreshToken),
            "127.0.0.1",
            CancellationToken.None);

        Assert.False(originalToken.IsActive);
        Assert.Equal(jwtTokenService.HashToken(rotated.RefreshToken),
            refreshRepository.RefreshTokens.Single(token => token.IsActive).TokenHash);
        Assert.NotEqual(originalToken.TokenHash, rotated.RefreshToken);
        Assert.InRange(
            rotated.ExpiresAt,
            DateTime.UtcNow.AddMinutes(19),
            DateTime.UtcNow.AddMinutes(20));
        Assert.InRange(
            refreshRepository.RefreshTokens.Single(token => token.IsActive).ExpiresAt,
            DateTime.UtcNow.AddDays(29),
            DateTime.UtcNow.AddDays(30));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RefreshAsync(
                new RefreshRequest(session.RefreshToken),
                "127.0.0.1",
                CancellationToken.None));

        var rotatedAgain = await service.RefreshAsync(
            new RefreshRequest(rotated.RefreshToken),
            "127.0.0.1",
            CancellationToken.None);
        Assert.NotEqual(rotated.RefreshToken, rotatedAgain.RefreshToken);
    }

    [Fact]
    public async Task Email_verification_token_is_hashed_and_consumed_once()
    {
        var userRepository = new InMemoryUserRepository();
        var refreshRepository = new InMemoryRefreshTokenRepository();
        var jwtTokenService = new StubJwtTokenService();
        var emailSender = new InMemoryEmailSender();
        var service = new AuthenticationService(
            userRepository,
            refreshRepository,
            jwtTokenService,
            new StubPasswordHasher(),
            new JwtOptions(),
            new AuthFlowOptions(),
            emailSender);
        var session = await service.RegisterAsync(
            new RegisterUserRequest("Ada", "Lovelace", "ada@example.com", "Password123!"),
            null,
            CancellationToken.None);

        await service.SendEmailVerificationAsync(session.User.Id, CancellationToken.None);
        var rawToken = jwtTokenService.GeneratedTokens.Last();
        var user = userRepository.Users[session.User.Id];
        Assert.NotEqual(rawToken, user.EmailVerificationTokenHash);
        Assert.Equal("ada@example.com", emailSender.Messages.Single().Recipient);

        await service.VerifyEmailAsync(rawToken, CancellationToken.None);

        Assert.True(user.IsEmailVerified);
        Assert.Null(user.EmailVerificationTokenHash);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.VerifyEmailAsync(rawToken, CancellationToken.None));
    }

    [Fact]
    public async Task Password_reset_consumes_token_updates_password_and_revokes_sessions()
    {
        var userRepository = new InMemoryUserRepository();
        var refreshRepository = new InMemoryRefreshTokenRepository();
        var jwtTokenService = new StubJwtTokenService();
        var service = new AuthenticationService(
            userRepository,
            refreshRepository,
            jwtTokenService,
            new StubPasswordHasher(),
            new JwtOptions(),
            new AuthFlowOptions(),
            new InMemoryEmailSender());
        var session = await service.RegisterAsync(
            new RegisterUserRequest("Ada", "Lovelace", "ada@example.com", "Password123!"),
            null,
            CancellationToken.None);

        await service.RequestPasswordResetAsync("ada@example.com", CancellationToken.None);
        var rawToken = jwtTokenService.GeneratedTokens.Last();
        Assert.Single(refreshRepository.RefreshTokens, token => token.IsActive);

        await service.ResetPasswordAsync(rawToken, "NewPassword123!", CancellationToken.None);

        Assert.Equal("hashed:NewPassword123!", userRepository.Users[session.User.Id].PasswordHash);
        Assert.DoesNotContain(refreshRepository.RefreshTokens, token => token.IsActive);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ResetPasswordAsync(rawToken, "AnotherPassword123!", CancellationToken.None));
    }

    [Fact]
    public async Task CreateWorkspaceAsync_creates_workspace_for_owner_and_membership()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            FirstName = "Grace",
            LastName = "Hopper",
            Email = "grace@example.com",
            PasswordHash = "hash",
            IsEmailVerified = true,
        };

        var userRepository = new InMemoryUserRepository();
        await userRepository.AddAsync(user, CancellationToken.None);

        var workspaceRepository = new InMemoryWorkspaceRepository();
        var service = new WorkspaceService(
            userRepository,
            workspaceRepository,
            workspaceRepository,
            new InMemoryEmailSender(),
            new AuthFlowOptions());

        var result = await service.CreateWorkspaceAsync(
            user.Id,
            new CreateWorkspaceRequest("Operations Hub", "Team workspace for runtime ops"),
            CancellationToken.None);

        Assert.Equal("operations-hub", result.Slug);
        Assert.Equal(WorkspaceRole.Owner, result.UserRole);
        Assert.Single(workspaceRepository.Workspaces);
        Assert.Equal(user.Id, workspaceRepository.Workspaces.Single().OwnerId);
    }

    [Fact]
    public async Task TransferOwnershipAsync_requires_member_and_moves_owner_role_atomically()
    {
        var ownerId = Guid.NewGuid();
        var newOwnerId = Guid.NewGuid();
        var workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            OwnerId = ownerId,
            Name = "Engineering",
            Slug = "engineering",
        };
        var ownerMembership = new WorkspaceMember
        {
            WorkspaceId = workspace.Id,
            UserId = ownerId,
            Role = WorkspaceRole.Owner,
        };
        var newOwnerMembership = new WorkspaceMember
        {
            WorkspaceId = workspace.Id,
            UserId = newOwnerId,
            Role = WorkspaceRole.Member,
        };
        var workspaceRepository = new InMemoryWorkspaceRepository();
        workspaceRepository.Workspaces.Add(workspace);
        workspaceRepository.Members.AddRange([ownerMembership, newOwnerMembership]);
        var service = new WorkspaceService(
            new InMemoryUserRepository(),
            workspaceRepository,
            workspaceRepository,
            new InMemoryEmailSender(),
            new AuthFlowOptions());

        var result = await service.TransferOwnershipAsync(
            ownerId,
            workspace.Id,
            newOwnerId,
            CancellationToken.None);

        Assert.Equal(newOwnerId, workspace.OwnerId);
        Assert.Equal(WorkspaceRole.Administrator, ownerMembership.Role);
        Assert.Equal(WorkspaceRole.Owner, newOwnerMembership.Role);
        Assert.Equal(WorkspaceRole.Administrator, result.UserRole);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.UpdateMemberRoleAsync(
                newOwnerId,
                workspace.Id,
                ownerId,
                new UpdateMemberRoleRequest(WorkspaceRole.Owner),
                CancellationToken.None));
    }

    private sealed class InMemoryUserRepository : IUserRepository
    {
        public Dictionary<Guid, User> Users { get; } = new();

        public Task AddAsync(User user, CancellationToken cancellationToken)
        {
            Users[user.Id] = user;
            return Task.CompletedTask;
        }

        public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken)
        {
            return Task.FromResult(Users.Values.FirstOrDefault(user => user.Email == email));
        }

        public Task<User?> GetByEmailVerificationTokenHashAsync(
            string tokenHash,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Users.Values.FirstOrDefault(user =>
                user.EmailVerificationTokenHash == tokenHash));
        }

        public Task<User?> GetByPasswordResetTokenHashAsync(
            string tokenHash,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(Users.Values.FirstOrDefault(user =>
                user.PasswordResetTokenHash == tokenHash));
        }

        public Task<bool> TryConsumeEmailVerificationTokenAsync(
            Guid userId,
            string tokenHash,
            DateTime nowUtc,
            CancellationToken cancellationToken)
        {
            if (!Users.TryGetValue(userId, out var user) ||
                user.IsEmailVerified ||
                user.EmailVerificationTokenHash != tokenHash ||
                user.EmailVerificationTokenExpiresAtUtc <= nowUtc)
            {
                return Task.FromResult(false);
            }

            user.EmailVerificationTokenHash = null;
            user.EmailVerificationTokenExpiresAtUtc = null;
            return Task.FromResult(true);
        }

        public Task<bool> TryConsumePasswordResetTokenAsync(
            Guid userId,
            string tokenHash,
            DateTime nowUtc,
            CancellationToken cancellationToken)
        {
            if (!Users.TryGetValue(userId, out var user) ||
                user.PasswordResetTokenHash != tokenHash ||
                user.PasswordResetTokenExpiresAtUtc <= nowUtc)
            {
                return Task.FromResult(false);
            }

            user.PasswordResetTokenHash = null;
            user.PasswordResetTokenExpiresAtUtc = null;
            return Task.FromResult(true);
        }

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            return Task.FromResult(Users.TryGetValue(id, out var user) ? user : null);
        }

        public Task UpdateAsync(User user, CancellationToken cancellationToken)
        {
            Users[user.Id] = user;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
    {
        public List<RefreshToken> RefreshTokens { get; } = new();

        public Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken)
        {
            RefreshTokens.Add(refreshToken);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<RefreshToken>>(
                RefreshTokens.Where(token => token.UserId == userId && token.IsActive).ToList());
        }

        public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
        {
            return Task.FromResult(RefreshTokens.FirstOrDefault(token => token.TokenHash == tokenHash));
        }

        public Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken)
        {
            var index = RefreshTokens.FindIndex(token => token.Id == refreshToken.Id);
            if (index >= 0)
            {
                RefreshTokens[index] = refreshToken;
            }
            return Task.CompletedTask;
        }

        public Task<bool> TryRotateAsync(
            RefreshToken currentToken,
            RefreshToken replacementToken,
            DateTime rotatedAtUtc,
            CancellationToken cancellationToken)
        {
            var storedToken = RefreshTokens.FirstOrDefault(token =>
                token.Id == currentToken.Id &&
                token.TokenHash == currentToken.TokenHash &&
                token.RevokedAt is null &&
                token.ExpiresAt > rotatedAtUtc);
            if (storedToken is null)
            {
                return Task.FromResult(false);
            }

            storedToken.RevokedAt = rotatedAtUtc;
            storedToken.RevokedByIp = currentToken.RevokedByIp;
            storedToken.ReplacedByTokenHash = replacementToken.TokenHash;
            RefreshTokens.Add(replacementToken);
            return Task.FromResult(true);
        }
    }

    private sealed class StubJwtTokenService : IJwtTokenService
    {
        public List<string> GeneratedTokens { get; } = new();

        public string GenerateAccessToken(User user, IEnumerable<string> permissions)
        {
            return $"access:{user.Id}:{string.Join(',', permissions)}";
        }

        public string GenerateRefreshToken()
        {
            var token = Guid.NewGuid().ToString("N");
            GeneratedTokens.Add(token);
            return token;
        }

        public string HashToken(string rawToken)
        {
            return $"hash:{rawToken}";
        }

    }

    private sealed class InMemoryEmailSender : IEmailSender
    {
        public List<(string Recipient, string Subject, string HtmlBody)> Messages { get; } = new();

        public Task SendAsync(
            string recipient,
            string subject,
            string htmlBody,
            CancellationToken cancellationToken)
        {
            Messages.Add((recipient, subject, htmlBody));
            return Task.CompletedTask;
        }
    }

    private sealed class StubPasswordHasher : IPasswordHasher
    {
        public string Hash(string password)
        {
            return $"hashed:{password}";
        }

        public bool Verify(string password, string hash)
        {
            return hash == $"hashed:{password}";
        }
    }

    private sealed class InMemoryWorkspaceRepository : IWorkspaceRepository, IWorkspaceOwnershipRepository
    {
        public List<Workspace> Workspaces { get; } = new();
        public List<WorkspaceMember> Members { get; } = new();
        public List<WorkspaceInvitation> Invitations { get; } = new();

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken)
        {
            Workspaces.Add(workspace);
            return Task.CompletedTask;
        }

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken)
        {
            Invitations.Add(invitation);
            return Task.CompletedTask;
        }

        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken)
        {
            Members.Add(member);
            return Task.CompletedTask;
        }

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        {
            return Task.FromResult(Workspaces.FirstOrDefault(workspace => workspace.Id == id));
        }

        public Task<bool> TransferOwnershipAsync(
            Guid workspaceId,
            Guid currentOwnerUserId,
            Guid newOwnerUserId,
            CancellationToken cancellationToken)
        {
            var workspace = Workspaces.FirstOrDefault(item =>
                item.Id == workspaceId && item.OwnerId == currentOwnerUserId);
            var formerOwner = Members.FirstOrDefault(item =>
                item.WorkspaceId == workspaceId && item.UserId == currentOwnerUserId);
            var newOwner = Members.FirstOrDefault(item =>
                item.WorkspaceId == workspaceId && item.UserId == newOwnerUserId);
            if (workspace is null || formerOwner is null || newOwner is null)
            {
                return Task.FromResult(false);
            }

            workspace.OwnerId = newOwnerUserId;
            formerOwner.Role = WorkspaceRole.Administrator;
            newOwner.Role = WorkspaceRole.Owner;
            return Task.FromResult(true);
        }

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken)
        {
            return Task.FromResult(Invitations.FirstOrDefault(invitation => invitation.Id == invitationId));
        }

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<WorkspaceMember>>(
                Members.Where(member => member.WorkspaceId == workspaceId).ToList());
        }

        public Task<WorkspaceMember?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
        {
            return Task.FromResult(Members.FirstOrDefault(member => member.WorkspaceId == workspaceId && member.UserId == userId));
        }

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<Workspace>>(
                Workspaces.Where(workspace => workspace.OwnerId == userId || workspace.Members.Any(member => member.UserId == userId)).ToList());
        }

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken)
        {
            return Task.FromResult(
                Invitations.FirstOrDefault(invitation =>
                    invitation.WorkspaceId == workspaceId &&
                    invitation.Email == email &&
                    invitation.Status == InvitationStatus.Pending));
        }

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<WorkspaceInvitation>>(
                Invitations.Where(invitation => invitation.Email == email && invitation.Status == InvitationStatus.Pending).ToList());
        }

        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken)
        {
            Members.Remove(member);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken)
        {
            var index = Workspaces.FindIndex(item => item.Id == workspace.Id);
            if (index >= 0)
            {
                Workspaces[index] = workspace;
            }
            return Task.CompletedTask;
        }

        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken)
        {
            var index = Invitations.FindIndex(item => item.Id == invitation.Id);
            if (index >= 0)
            {
                Invitations[index] = invitation;
            }
            return Task.CompletedTask;
        }

        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken)
        {
            var index = Members.FindIndex(item => item.Id == member.Id);
            if (index >= 0)
            {
                Members[index] = member;
            }
            return Task.CompletedTask;
        }
    }
}
