using System.Diagnostics;
using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed class IntegrationService : IIntegrationService
{
    private static readonly TimeSpan TokenRefreshSkew = TimeSpan.FromMinutes(5);
    private readonly IUserRepository _userRepository;
    private readonly IWorkspaceRepository _workspaceRepository;
    private readonly IIntegrationRepository _integrationRepository;
    private readonly IIntegrationCredentialProtector _credentialProtector;
    private readonly IIntegrationRefreshLock _refreshLock;
    private readonly IAuditRepository? _auditRepository;
    private readonly IReadOnlyDictionary<IntegrationProvider, IIntegrationConnector> _connectors;
    private readonly IReadOnlyDictionary<IntegrationProvider, IIntegrationTokenRefresher> _tokenRefreshers;
    private readonly IReadOnlyDictionary<IntegrationProvider, IIntegrationOAuthProvider> _oauthProviders;

    public IntegrationService(
        IUserRepository userRepository,
        IWorkspaceRepository workspaceRepository,
        IIntegrationRepository integrationRepository,
        IIntegrationCredentialProtector credentialProtector,
        IIntegrationRefreshLock refreshLock,
        IEnumerable<IIntegrationConnector> connectors,
        IEnumerable<IIntegrationTokenRefresher> tokenRefreshers,
        IEnumerable<IIntegrationOAuthProvider>? oauthProviders = null,
        IAuditRepository? auditRepository = null)
    {
        _userRepository = userRepository;
        _workspaceRepository = workspaceRepository;
        _integrationRepository = integrationRepository;
        _credentialProtector = credentialProtector;
        _refreshLock = refreshLock;
        _auditRepository = auditRepository;
        _connectors = connectors.ToDictionary(connector => connector.Provider);
        _tokenRefreshers = tokenRefreshers
            .SelectMany(refresher => refresher.Providers.Select(provider => (provider, refresher)))
            .ToDictionary(item => item.provider, item => item.refresher);
        _oauthProviders = (oauthProviders ?? [])
            .SelectMany(oauthProvider => oauthProvider.Providers.Select(provider => (provider, oauthProvider)))
            .ToDictionary(item => item.provider, item => item.oauthProvider);
    }

    public async Task<IReadOnlyList<IntegrationConnectionDto>> ListAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMembershipAsync(userId, workspaceId, cancellationToken);

        var connections = await _integrationRepository.ListForWorkspaceAsync(workspaceId, cancellationToken);
        return connections
            .OrderByDescending(connection => connection.UpdatedAt)
            .Select(Map)
            .ToList();
    }

    public async Task<IntegrationConnectionDto> RefreshHealthAsync(Guid userId, Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        await EnsureWorkspaceManagerAsync(userId, workspaceId, cancellationToken);

        var connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken)
            ?? throw new InvalidOperationException("Connection not found.");

        if (connection.WorkspaceId != workspaceId)
        {
            throw new InvalidOperationException("Connection does not belong to this workspace.");
        }

        if (connection.AccessTokenExpiresAtUtc is { } expiresAt &&
            expiresAt <= DateTime.UtcNow.Add(TokenRefreshSkew))
        {
            await using var refreshLock = await _refreshLock.AcquireAsync(connectionId, cancellationToken);
            connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken)
                ?? throw new InvalidOperationException("Connection not found.");

            if (connection.WorkspaceId != workspaceId)
            {
                throw new InvalidOperationException("Connection does not belong to this workspace.");
            }

            return await RefreshHealthAndAuditAsync(
                userId,
                connection,
                cancellationToken);
        }

        return await RefreshHealthAndAuditAsync(userId, connection, cancellationToken);
    }

    public async Task<string> GetAccessTokenForSourceSyncAsync(
        Guid workspaceId,
        Guid connectionId,
        CancellationToken cancellationToken)
    {
        var connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken)
            ?? throw new IntegrationCredentialRequiresReauthorizationException(
                "The connected integration was removed. Reconnect it to resume synchronization.");
        if (connection.WorkspaceId != workspaceId)
        {
            throw new UnauthorizedAccessException("The integration does not belong to this workspace.");
        }

        if (connection.AccessTokenExpiresAtUtc is { } expiresAt &&
            expiresAt <= DateTime.UtcNow.Add(TokenRefreshSkew))
        {
            await using var refreshLock = await _refreshLock.AcquireAsync(connectionId, cancellationToken);
            connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken)
                ?? throw new IntegrationCredentialRequiresReauthorizationException(
                    "The connected integration was removed. Reconnect it to resume synchronization.");
            if (connection.WorkspaceId != workspaceId)
            {
                throw new UnauthorizedAccessException("The integration does not belong to this workspace.");
            }

            if (connection.AccessTokenExpiresAtUtc is { } currentExpiry &&
                currentExpiry <= DateTime.UtcNow.Add(TokenRefreshSkew))
            {
                await RefreshHealthCoreAsync(connection, cancellationToken);
                connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken)
                    ?? throw new IntegrationCredentialRequiresReauthorizationException(
                        "The connected integration was removed. Reconnect it to resume synchronization.");
            }
        }

        if (connection.Status != IntegrationStatus.Connected ||
            string.IsNullOrWhiteSpace(connection.AccessTokenEncrypted))
        {
            throw new IntegrationCredentialRequiresReauthorizationException(
                $"{connection.Provider} must be connected again before its sources can synchronize.");
        }

        return _credentialProtector.Unprotect(connection.AccessTokenEncrypted);
    }

    private async Task<IntegrationConnectionDto> RefreshHealthCoreAsync(
        IntegrationConnection connection,
        CancellationToken cancellationToken)
    {
        if (!_connectors.TryGetValue(connection.Provider, out var connector))
        {
            connection.Status = IntegrationStatus.NeedsConfiguration;
            connection.HealthMessage = $"The {connection.Provider} connector is not configured in this deployment.";
        }
        else if (string.IsNullOrWhiteSpace(connection.AccessTokenEncrypted))
        {
            connection.Status = IntegrationStatus.NeedsConfiguration;
            connection.HealthMessage = $"{connection.Provider} must be authorized again.";
        }
        else
        {
            try
            {
                var accessToken = _credentialProtector.Unprotect(connection.AccessTokenEncrypted);

                var now = DateTime.UtcNow;
                var shouldCheckConnection = true;
                if (connection.AccessTokenExpiresAtUtc is { } accessTokenExpiresAt &&
                    accessTokenExpiresAt <= now.Add(TokenRefreshSkew))
                {
                    if (string.IsNullOrWhiteSpace(connection.RefreshTokenEncrypted) ||
                        connection.RefreshTokenExpiresAtUtc is { } refreshTokenExpiresAt &&
                        refreshTokenExpiresAt <= now)
                    {
                        connection.Status = IntegrationStatus.NeedsConfiguration;
                        connection.HealthMessage = $"{connection.Provider} must be authorized again.";
                        shouldCheckConnection = false;
                    }
                    else if (!_tokenRefreshers.TryGetValue(connection.Provider, out var tokenRefresher))
                    {
                        connection.Status = IntegrationStatus.NeedsConfiguration;
                        connection.HealthMessage = $"Token refresh for {connection.Provider} is not configured.";
                        shouldCheckConnection = false;
                    }
                    else
                    {
                        try
                        {
                            var refreshToken = _credentialProtector.Unprotect(connection.RefreshTokenEncrypted);
                            var refreshedToken = await tokenRefresher.RefreshAsync(
                                connection.Provider,
                                refreshToken,
                                cancellationToken);
                            connection.AccessTokenEncrypted = _credentialProtector.Protect(refreshedToken.AccessToken);
                            if (!string.IsNullOrWhiteSpace(refreshedToken.RefreshToken))
                            {
                                connection.RefreshTokenEncrypted = _credentialProtector.Protect(refreshedToken.RefreshToken);
                                connection.RefreshTokenExpiresAtUtc = refreshedToken.RefreshTokenExpiresAtUtc;
                            }
                            else if (refreshedToken.RefreshTokenExpiresAtUtc is { } refreshExpiresAt)
                            {
                                connection.RefreshTokenExpiresAtUtc = refreshExpiresAt;
                            }
                            connection.AccessTokenExpiresAtUtc = refreshedToken.AccessTokenExpiresAtUtc;
                            connection.Scopes = refreshedToken.Scopes ?? connection.Scopes;
                            accessToken = refreshedToken.AccessToken;
                        }
                        catch (IntegrationTokenRefreshRejectedException exception)
                        {
                            connection.Status = IntegrationStatus.NeedsConfiguration;
                            connection.HealthMessage = exception.Message;
                            shouldCheckConnection = false;
                        }
                        catch (HttpRequestException)
                        {
                            connection.Status = IntegrationStatus.Error;
                            connection.HealthMessage = $"{connection.Provider} could not refresh this connection. Retry later.";
                            shouldCheckConnection = false;
                        }
                    }
                }

                if (shouldCheckConnection)
                {
                    var result = await connector.CheckAsync(accessToken, cancellationToken);

                    connection.Status = result.IsConnected ? IntegrationStatus.Connected : IntegrationStatus.Error;
                    connection.HealthMessage = result.Message;
                    if (result.IsConnected)
                    {
                        connection.ExternalAccountId = result.ExternalAccountId ?? connection.ExternalAccountId;
                        connection.DisplayName = result.AccountName ?? connection.DisplayName;
                        connection.Scopes = result.Scopes ?? connection.Scopes;
                    }
                }
            }
            catch (IntegrationCredentialRequiresReauthorizationException exception)
            {
                connection.Status = IntegrationStatus.NeedsConfiguration;
                connection.HealthMessage = exception.Message;
            }
        }

        connection.LastHealthCheckedAt = DateTime.UtcNow;
        connection.UpdatedAt = DateTime.UtcNow;

        await _integrationRepository.UpdateAsync(connection, cancellationToken);
        return Map(connection);
    }

    public async Task RemoveAsync(Guid userId, Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        await EnsureWorkspaceManagerAsync(userId, workspaceId, cancellationToken);

        var connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken)
            ?? throw new InvalidOperationException("Connection not found.");

        if (connection.WorkspaceId != workspaceId)
        {
            throw new InvalidOperationException("Connection does not belong to this workspace.");
        }

        if (_oauthProviders.TryGetValue(connection.Provider, out var oauthProvider) &&
            oauthProvider.IsConfigured(connection.Provider) &&
            oauthProvider.SupportsRevocation(connection.Provider) &&
            !string.IsNullOrWhiteSpace(connection.AccessTokenEncrypted))
        {
            var accessToken = _credentialProtector.Unprotect(connection.AccessTokenEncrypted);
            var refreshToken = string.IsNullOrWhiteSpace(connection.RefreshTokenEncrypted)
                ? null
                : _credentialProtector.Unprotect(connection.RefreshTokenEncrypted);
            await oauthProvider.RevokeAsync(
                connection.Provider,
                accessToken,
                refreshToken,
                cancellationToken);
        }

        await _integrationRepository.RemoveAsync(connection, cancellationToken);
        await RecordLifecycleAuditAsync(
            connection,
            userId,
            "Disconnected",
            "Disconnect",
            "Succeeded",
            null,
            cancellationToken);
    }

    private async Task<IntegrationConnectionDto> RefreshHealthAndAuditAsync(
        Guid userId,
        IntegrationConnection connection,
        CancellationToken cancellationToken)
    {
        var result = await RefreshHealthCoreAsync(connection, cancellationToken);
        var succeeded = connection.Status == IntegrationStatus.Connected;
        ToolMeshTelemetry.RecordIntegrationHealthCheck(
            connection.Provider.ToString(),
            connection.Status.ToString());
        await RecordLifecycleAuditAsync(
            connection,
            userId,
            "HealthChecked",
            "HealthCheck",
            connection.Status.ToString(),
            succeeded ? null : connection.Status.ToString(),
            cancellationToken);
        return result;
    }

    private Task RecordLifecycleAuditAsync(
        IntegrationConnection connection,
        Guid actorUserId,
        string action,
        string operation,
        string outcome,
        string? failureClassification,
        CancellationToken cancellationToken) =>
        _auditRepository?.AddAsync(
            new AuditEvent
            {
                WorkspaceId = connection.WorkspaceId,
                ActorUserId = actorUserId,
                EventType = "IntegrationLifecycle",
                Action = action,
                TargetType = "IntegrationConnection",
                TargetResource = connection.Id.ToString("D"),
                Provider = connection.Provider.ToString(),
                Operation = operation,
                Outcome = outcome,
                FailureClassification = failureClassification,
                RedactedDetailsJson = JsonSerializer.Serialize(new
                {
                    status = connection.Status.ToString(),
                }),
                CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
                OccurredAtUtc = DateTime.UtcNow,
            },
            cancellationToken) ?? Task.CompletedTask;

    private async Task EnsureWorkspaceMembershipAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, user.Id, cancellationToken);
        if (membership is null)
        {
            throw new UnauthorizedAccessException("You are not a member of this workspace.");
        }
    }

    private async Task EnsureWorkspaceManagerAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, user.Id, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");
        if (membership.Role is not WorkspaceRole.Owner and not WorkspaceRole.Administrator)
        {
            throw new UnauthorizedAccessException("Only workspace owners and administrators can manage integrations.");
        }
    }

    private static IntegrationConnectionDto Map(IntegrationConnection connection)
    {
        return new IntegrationConnectionDto(
            connection.Id,
            connection.WorkspaceId,
            connection.UserId,
            connection.Provider.ToString(),
            connection.DisplayName,
            connection.ExternalAccountId,
            connection.Status.ToString(),
            connection.HealthMessage,
            connection.CreatedAt,
            connection.UpdatedAt,
            connection.LastHealthCheckedAt,
            connection.Scopes,
            connection.AccessTokenExpiresAtUtc,
            connection.RefreshTokenExpiresAtUtc);
    }
}
