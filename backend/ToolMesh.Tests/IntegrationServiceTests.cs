using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using ToolMesh.Infrastructure.Integrations;

namespace ToolMesh.Tests;

public sealed class IntegrationServiceTests
{
    [Fact]
    public async Task RefreshHealthAsync_records_a_redacted_integration_lifecycle_event()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        var auditRepository = new AuditRepositoryStub();
        var service = CreateService(
            protector,
            new StubIntegrationRepository(connection),
            new StubConnector(),
            new StubTokenRefresher(
                _ => Task.FromResult(
                    new IntegrationOAuthToken(
                        "new-access",
                        "new-refresh",
                        "read:user",
                        DateTime.UtcNow.AddHours(8),
                        DateTime.UtcNow.AddMonths(6))),
                () => false),
            new StubRefreshLock(),
            auditRepository);

        await service.RefreshHealthAsync(
            connection.UserId,
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        var auditEvent = Assert.Single(auditRepository.Events);
        Assert.Equal(connection.WorkspaceId, auditEvent.WorkspaceId);
        Assert.Equal(connection.UserId, auditEvent.ActorUserId);
        Assert.Equal("IntegrationLifecycle", auditEvent.EventType);
        Assert.Equal("HealthChecked", auditEvent.Action);
        Assert.Equal(connection.Id.ToString("D"), auditEvent.TargetResource);
        Assert.Equal("Connected", auditEvent.Outcome);
        Assert.DoesNotContain("new-access", auditEvent.RedactedDetailsJson);
        Assert.DoesNotContain("new-refresh", auditEvent.RedactedDetailsJson);
    }

    [Fact]
    public async Task RefreshHealthAsync_rotates_near_expiry_credentials_before_checking_provider()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        var integrationRepository = new StubIntegrationRepository(connection);
        var connector = new StubConnector();
        var refreshLock = new StubRefreshLock();
        var refresher = new StubTokenRefresher(
            _ => Task.FromResult(
                new IntegrationOAuthToken(
                    "new-access",
                    "rotated-refresh",
                    "read:user",
                    DateTime.UtcNow.AddHours(8),
                    DateTime.UtcNow.AddMonths(6))),
            () => refreshLock.IsHeld);
        var service = CreateService(protector, integrationRepository, connector, refresher, refreshLock);

        var result = await service.RefreshHealthAsync(
            connection.UserId,
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        Assert.Equal("old-refresh", refresher.LastRefreshToken);
        Assert.Equal("new-access", connector.LastAccessToken);
        Assert.Equal("new-access", protector.Unprotect(connection.AccessTokenEncrypted!));
        Assert.Equal("rotated-refresh", protector.Unprotect(connection.RefreshTokenEncrypted!));
        Assert.Equal("Connected", result.Status);
        Assert.True(integrationRepository.WasUpdated);
        Assert.True(refreshLock.WasAcquired);
        Assert.True(refreshLock.WasReleased);
        Assert.True(refresher.LockWasHeldDuringRefresh);
    }

    [Fact]
    public async Task RefreshHealthAsync_requires_reauthorization_when_refresh_token_is_rejected()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        var integrationRepository = new StubIntegrationRepository(connection);
        var connector = new StubConnector();
        var refreshLock = new StubRefreshLock();
        var refresher = new StubTokenRefresher(
            _ => throw new IntegrationTokenRefreshRejectedException("Reauthorize this connection."),
            () => refreshLock.IsHeld);
        var service = CreateService(protector, integrationRepository, connector, refresher, refreshLock);

        var result = await service.RefreshHealthAsync(
            connection.UserId,
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        Assert.Equal("NeedsConfiguration", result.Status);
        Assert.Contains("Reauthorize", result.HealthMessage, StringComparison.Ordinal);
        Assert.Null(connector.LastAccessToken);
        Assert.True(integrationRepository.WasUpdated);
        Assert.True(refreshLock.WasAcquired);
        Assert.True(refreshLock.WasReleased);
        Assert.True(refresher.LockWasHeldDuringRefresh);
    }

    [Fact]
    public async Task RefreshHealthAsync_uses_credentials_refreshed_by_another_request_while_waiting_for_lock()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        var integrationRepository = new StubIntegrationRepository(connection);
        var connector = new StubConnector();
        var refreshLock = new StubRefreshLock(() =>
        {
            connection.AccessTokenEncrypted = protector.Protect("refreshed-by-peer");
            connection.RefreshTokenEncrypted = protector.Protect("rotated-by-peer");
            connection.AccessTokenExpiresAtUtc = DateTime.UtcNow.AddHours(8);
            connection.RefreshTokenExpiresAtUtc = DateTime.UtcNow.AddMonths(6);
        });
        var refresher = new StubTokenRefresher(
            _ => throw new InvalidOperationException("The already-refreshed token must not be refreshed again."),
            () => refreshLock.IsHeld);
        var service = CreateService(protector, integrationRepository, connector, refresher, refreshLock);

        var result = await service.RefreshHealthAsync(
            connection.UserId,
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        Assert.Equal("refreshed-by-peer", connector.LastAccessToken);
        Assert.Equal(0, refresher.RefreshCallCount);
        Assert.Equal("Connected", result.Status);
        Assert.True(integrationRepository.WasUpdated);
        Assert.True(refreshLock.WasAcquired);
        Assert.True(refreshLock.WasReleased);
    }

    [Fact]
    public async Task RefreshHealthAsync_preserves_refresh_token_when_provider_does_not_rotate_it()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        var originalRefreshExpiresAt = connection.RefreshTokenExpiresAtUtc;
        var integrationRepository = new StubIntegrationRepository(connection);
        var connector = new StubConnector();
        var refreshLock = new StubRefreshLock();
        var refresher = new StubTokenRefresher(
            _ => Task.FromResult(
                new IntegrationOAuthToken(
                    "new-access",
                    null,
                    null,
                    DateTime.UtcNow.AddHours(8),
                    null)),
            () => refreshLock.IsHeld);
        var service = CreateService(protector, integrationRepository, connector, refresher, refreshLock);

        await service.RefreshHealthAsync(
            connection.UserId,
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        Assert.Equal("old-refresh", protector.Unprotect(connection.RefreshTokenEncrypted!));
        Assert.Equal(originalRefreshExpiresAt, connection.RefreshTokenExpiresAtUtc);
        Assert.Equal("new-access", protector.Unprotect(connection.AccessTokenEncrypted!));
    }

    [Fact]
    public async Task RefreshHealthAsync_does_not_refresh_or_lock_non_expiring_credentials()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        connection.AccessTokenExpiresAtUtc = null;
        connection.RefreshTokenEncrypted = null;
        connection.RefreshTokenExpiresAtUtc = null;
        var integrationRepository = new StubIntegrationRepository(connection);
        var connector = new StubConnector();
        var refreshLock = new StubRefreshLock();
        var refresher = new StubTokenRefresher(
            _ => throw new InvalidOperationException("A non-expiring token must not be refreshed."),
            () => refreshLock.IsHeld);
        var service = CreateService(protector, integrationRepository, connector, refresher, refreshLock);

        var result = await service.RefreshHealthAsync(
            connection.UserId,
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        Assert.Equal("old-access", connector.LastAccessToken);
        Assert.Equal(0, refresher.RefreshCallCount);
        Assert.Equal("Connected", result.Status);
        Assert.False(refreshLock.WasAcquired);
        Assert.False(refreshLock.WasReleased);
    }

    [Fact]
    public async Task GetAccessTokenForSourceSyncAsync_returns_only_connected_integration_tokens()
    {
        var protector = CreateProtector();
        var connection = CreateExpiringConnection(protector);
        connection.Provider = IntegrationProvider.Notion;
        connection.AccessTokenExpiresAtUtc = null;
        connection.RefreshTokenEncrypted = null;
        connection.RefreshTokenExpiresAtUtc = null;
        var refreshLock = new StubRefreshLock();
        var service = CreateService(
            protector,
            new StubIntegrationRepository(connection),
            new StubConnector(),
            new StubTokenRefresher(_ => throw new InvalidOperationException("Unexpected refresh."), () => false),
            refreshLock);

        var token = await service.GetAccessTokenForSourceSyncAsync(
            connection.WorkspaceId,
            connection.Id,
            CancellationToken.None);

        Assert.Equal("old-access", token);
        Assert.False(refreshLock.WasAcquired);
    }

    private static IntegrationService CreateService(
        IIntegrationCredentialProtector protector,
        StubIntegrationRepository integrationRepository,
        StubConnector connector,
        StubTokenRefresher refresher,
        StubRefreshLock refreshLock,
        IAuditRepository? auditRepository = null)
    {
        return new IntegrationService(
            new StubUserRepository(),
            new StubWorkspaceRepository(),
            integrationRepository,
            protector,
            refreshLock,
            [connector],
            [refresher],
            auditRepository: auditRepository);
    }

    private sealed class AuditRepositoryStub : IAuditRepository
    {
        public List<AuditEvent> Events { get; } = [];

        public Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<long> CountAsync(AuditEventFilter filter, CancellationToken cancellationToken) =>
            Task.FromResult((long)Events.Count);

        public Task<IReadOnlyList<AuditEvent>> ListAsync(
            AuditEventFilter filter,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>(Events.Skip(offset).Take(limit).ToArray());
    }

    private static IntegrationConnection CreateExpiringConnection(IIntegrationCredentialProtector protector)
    {
        return new IntegrationConnection
        {
            Id = Guid.NewGuid(),
            WorkspaceId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Provider = IntegrationProvider.GitHub,
            DisplayName = "ToolMesh",
            ExternalAccountId = "42",
            AccessTokenEncrypted = protector.Protect("old-access"),
            RefreshTokenEncrypted = protector.Protect("old-refresh"),
            AccessTokenExpiresAtUtc = DateTime.UtcNow.AddMinutes(1),
            RefreshTokenExpiresAtUtc = DateTime.UtcNow.AddDays(2),
            Status = IntegrationStatus.Connected,
        };
    }

    private static AesIntegrationCredentialProtector CreateProtector()
    {
        var key = Convert.ToBase64String(Enumerable.Range(0, 32).Select(value => (byte)value).ToArray());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IntegrationCredentials:EncryptionKey"] = key,
            })
            .Build();
        return new AesIntegrationCredentialProtector(configuration);
    }

    private sealed class StubConnector : IIntegrationConnector
    {
        public IntegrationProvider Provider => IntegrationProvider.GitHub;
        public string? LastAccessToken { get; private set; }

        public Task<IntegrationProviderCheck> CheckAsync(string accessToken, CancellationToken cancellationToken)
        {
            LastAccessToken = accessToken;
            return Task.FromResult(new IntegrationProviderCheck(
                true,
                "42",
                "toolmesh-user",
                "read:user",
                "Connected."));
        }
    }

    private sealed class StubTokenRefresher(
        Func<string, Task<IntegrationOAuthToken>> refresh,
        Func<bool> isLockHeld) : IIntegrationTokenRefresher
    {
        public IReadOnlyCollection<IntegrationProvider> Providers => [IntegrationProvider.GitHub];
        public string? LastRefreshToken { get; private set; }
        public int RefreshCallCount { get; private set; }
        public bool LockWasHeldDuringRefresh { get; private set; }

        public Task<IntegrationOAuthToken> RefreshAsync(
            IntegrationProvider provider,
            string refreshToken,
            CancellationToken cancellationToken)
        {
            Assert.Equal(IntegrationProvider.GitHub, provider);
            RefreshCallCount++;
            LastRefreshToken = refreshToken;
            LockWasHeldDuringRefresh = isLockHeld();
            return refresh(refreshToken);
        }
    }

    private sealed class StubRefreshLock(Action? onAcquired = null) : IIntegrationRefreshLock
    {
        public bool WasAcquired { get; private set; }
        public bool WasReleased { get; private set; }
        public bool IsHeld { get; private set; }

        public Task<IAsyncDisposable> AcquireAsync(Guid connectionId, CancellationToken cancellationToken) =>
            Acquire();

        private Task<IAsyncDisposable> Acquire()
        {
            WasAcquired = true;
            IsHeld = true;
            onAcquired?.Invoke();
            return Task.FromResult<IAsyncDisposable>(new StubLockLease(() =>
            {
                WasReleased = true;
                IsHeld = false;
            }));
        }
    }

    private sealed class StubLockLease(Action release) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            release();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class StubIntegrationRepository(IntegrationConnection connection) : IIntegrationRepository
    {
        public bool WasUpdated { get; private set; }

        public Task<IntegrationConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<IntegrationConnection?>(id == connection.Id ? connection : null);

        public Task<IntegrationConnection?> GetForWorkspaceAsync(
            Guid workspaceId,
            IntegrationProvider provider,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<IntegrationConnection>> ListForWorkspaceAsync(
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(IntegrationConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(IntegrationConnection value, CancellationToken cancellationToken)
        {
            WasUpdated = value.Id == connection.Id;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(IntegrationConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubUserRepository : IUserRepository
    {
        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<User?>(new User { Id = id });

        public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<User?> GetByEmailVerificationTokenHashAsync(
            string tokenHash,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<User?> GetByPasswordResetTokenHashAsync(
            string tokenHash,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> TryConsumeEmailVerificationTokenAsync(
            Guid userId,
            string tokenHash,
            DateTime nowUtc,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> TryConsumePasswordResetTokenAsync(
            Guid userId,
            string tokenHash,
            DateTime nowUtc,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(User user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(User user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubWorkspaceRepository : IWorkspaceRepository
    {
        public Task<WorkspaceMember?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceMember?>(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Owner,
            });

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
