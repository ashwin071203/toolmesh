using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StackExchange.Redis;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class IntegrationOAuthService : IIntegrationOAuthService
{
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);
    private static readonly IReadOnlyDictionary<IntegrationProvider, (string Name, string Scopes)> Catalog =
        new Dictionary<IntegrationProvider, (string, string)>
        {
            [IntegrationProvider.GitHub] = ("GitHub", "read:user offline_access"),
            [IntegrationProvider.Gmail] = ("Gmail", "openid email https://www.googleapis.com/auth/gmail.readonly"),
            [IntegrationProvider.Slack] = ("Slack", "users:read channels:read channels:history"),
            [IntegrationProvider.Notion] = ("Notion", "Configured by the Notion integration capabilities"),
            [IntegrationProvider.GoogleDrive] = (
                "Google Drive",
                "openid email https://www.googleapis.com/auth/drive.readonly"),
        };

    private readonly IDatabase _database;
    private readonly IUserRepository _userRepository;
    private readonly IWorkspaceRepository _workspaceRepository;
    private readonly IIntegrationRepository _integrationRepository;
    private readonly IIntegrationCredentialProtector _credentialProtector;
    private readonly IReadOnlyDictionary<IntegrationProvider, IIntegrationOAuthProvider> _oauthProviders;
    private readonly IReadOnlyDictionary<IntegrationProvider, IIntegrationConnector> _connectors;

    public IntegrationOAuthService(
        IConnectionMultiplexer redis,
        IUserRepository userRepository,
        IWorkspaceRepository workspaceRepository,
        IIntegrationRepository integrationRepository,
        IIntegrationCredentialProtector credentialProtector,
        IEnumerable<IIntegrationOAuthProvider> oauthProviders,
        IEnumerable<IIntegrationConnector> connectors)
    {
        _database = redis.GetDatabase();
        _userRepository = userRepository;
        _workspaceRepository = workspaceRepository;
        _integrationRepository = integrationRepository;
        _credentialProtector = credentialProtector;
        _oauthProviders = oauthProviders
            .SelectMany(client => client.Providers.Select(provider => (provider, client)))
            .ToDictionary(item => item.provider, item => item.client);
        _connectors = connectors.ToDictionary(connector => connector.Provider);
    }

    public IReadOnlyList<IntegrationProviderCatalogDto> GetCatalog()
    {
        return Catalog
            .Select(item => new IntegrationProviderCatalogDto(
                item.Key.ToString(),
                item.Value.Name,
                _credentialProtector.IsConfigured &&
                _oauthProviders.TryGetValue(item.Key, out var oauthProvider) &&
                oauthProvider.IsConfigured(item.Key),
                item.Value.Scopes))
            .ToList();
    }

    public async Task<string> CreateAuthorizationUrlAsync(
        Guid userId,
        Guid workspaceId,
        IntegrationProvider provider,
        CancellationToken cancellationToken)
    {
        var (oauthProvider, _) = GetProvider(provider);
        await EnsureWorkspaceManagerAsync(userId, workspaceId, cancellationToken);
        _credentialProtector.EnsureConfigured();
        if (!oauthProvider.IsConfigured(provider))
        {
            throw new IntegrationOAuthException($"{Catalog[provider].Name} OAuth is not configured in this deployment.");
        }

        var state = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        string? codeVerifier = null;
        string? codeChallenge = null;
        if (oauthProvider.SupportsPkce(provider))
        {
            codeVerifier = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            codeChallenge = Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
        }

        var stateValue = JsonSerializer.Serialize(new OAuthState(userId, workspaceId, provider, codeVerifier));
        var authorizationUrl = oauthProvider.CreateAuthorizationUrl(provider, state, codeChallenge);
        await _database.StringSetAsync(
            StateKey(provider, state),
            stateValue,
            StateLifetime);

        return authorizationUrl;
    }

    public async Task CompleteAuthorizationAsync(
        IntegrationProvider provider,
        string code,
        string state,
        CancellationToken cancellationToken)
    {
        var (oauthProvider, connector) = GetProvider(provider);
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state) || state.Length > 128)
        {
            throw new IntegrationOAuthException("The OAuth authorization response is invalid.");
        }

        var stateValue = await _database.StringGetDeleteAsync(StateKey(provider, state));
        if (stateValue.IsNullOrEmpty)
        {
            throw new IntegrationOAuthException("The OAuth authorization request expired or was already used.");
        }

        OAuthState? oauthState;
        try
        {
            oauthState = JsonSerializer.Deserialize<OAuthState>(stateValue.ToString());
        }
        catch (JsonException)
        {
            throw new IntegrationOAuthException("The OAuth authorization state is invalid.");
        }

        if (oauthState is null ||
            oauthState.UserId == Guid.Empty ||
            oauthState.WorkspaceId == Guid.Empty ||
            oauthState.Provider != provider ||
            (oauthProvider.SupportsPkce(provider) && string.IsNullOrWhiteSpace(oauthState.CodeVerifier)))
        {
            throw new IntegrationOAuthException("The OAuth authorization state is invalid.");
        }

        await EnsureWorkspaceManagerAsync(oauthState.UserId, oauthState.WorkspaceId, cancellationToken);
        var token = await oauthProvider.ExchangeCodeAsync(
            provider,
            code,
            oauthState.CodeVerifier,
            cancellationToken);
        var account = await connector.CheckAsync(token.AccessToken, cancellationToken);
        if (!account.IsConnected || string.IsNullOrWhiteSpace(account.ExternalAccountId))
        {
            throw new IntegrationOAuthException(account.Message);
        }

        var existingConnection = await _integrationRepository.GetForWorkspaceAsync(
            oauthState.WorkspaceId,
            provider,
            cancellationToken);
        var isNewConnection = existingConnection is null;
        var connection = existingConnection ?? new IntegrationConnection
        {
            WorkspaceId = oauthState.WorkspaceId,
            UserId = oauthState.UserId,
            Provider = provider,
        };

        connection.UserId = oauthState.UserId;
        connection.DisplayName = token.AccountName ?? account.AccountName ?? Catalog[provider].Name;
        connection.ExternalAccountId = token.ExternalAccountId ?? account.ExternalAccountId;
        connection.AccessTokenEncrypted = _credentialProtector.Protect(token.AccessToken);
        connection.RefreshTokenEncrypted = string.IsNullOrWhiteSpace(token.RefreshToken)
            ? null
            : _credentialProtector.Protect(token.RefreshToken);
        connection.AccessTokenExpiresAtUtc = token.AccessTokenExpiresAtUtc;
        connection.RefreshTokenExpiresAtUtc = token.RefreshTokenExpiresAtUtc;
        connection.Scopes = string.IsNullOrWhiteSpace(account.Scopes) ? token.Scopes : account.Scopes;
        connection.Status = IntegrationStatus.Connected;
        connection.HealthMessage = account.Message;
        connection.LastHealthCheckedAt = DateTime.UtcNow;
        connection.UpdatedAt = DateTime.UtcNow;

        if (isNewConnection)
        {
            await _integrationRepository.AddAsync(connection, cancellationToken);
        }
        else
        {
            await _integrationRepository.UpdateAsync(connection, cancellationToken);
        }
    }

    private (IIntegrationOAuthProvider OAuthProvider, IIntegrationConnector Connector) GetProvider(
        IntegrationProvider provider)
    {
        if (!Catalog.ContainsKey(provider))
        {
            throw new IntegrationOAuthException("The requested integration provider is not supported.");
        }

        if (!_oauthProviders.TryGetValue(provider, out var oauthProvider) ||
            !_connectors.TryGetValue(provider, out var connector))
        {
            throw new IntegrationOAuthException($"{Catalog[provider].Name} is not available in this deployment.");
        }

        return (oauthProvider, connector);
    }

    private async Task EnsureWorkspaceManagerAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        if (await _userRepository.GetByIdAsync(userId, cancellationToken) is null)
        {
            throw new IntegrationOAuthException("The requesting user no longer exists.");
        }

        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken);
        if (membership is null)
        {
            throw new IntegrationOAuthException("The requesting user is not a member of this workspace.");
        }

        if (membership.Role is not WorkspaceRole.Owner and not WorkspaceRole.Administrator)
        {
            throw new IntegrationOAuthException(
                "Only workspace owners and administrators can connect integrations.");
        }
    }

    private static string StateKey(IntegrationProvider provider, string state) =>
        $"toolmesh:oauth:{provider.ToString().ToLowerInvariant()}:{state}";

    private static string Base64UrlEncode(byte[] value)
    {
        return Convert.ToBase64String(value)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private sealed record OAuthState(
        Guid UserId,
        Guid WorkspaceId,
        IntegrationProvider Provider,
        string? CodeVerifier);
}
