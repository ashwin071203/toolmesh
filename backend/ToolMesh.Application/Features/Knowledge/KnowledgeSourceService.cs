using System.Diagnostics;
using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed class KnowledgeSourceService : IKnowledgeSourceService
{
    private static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RetryBaseInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SyncLease = TimeSpan.FromMinutes(3);
    private const int MaximumSyncFailures = 5;
    private readonly IWorkspaceRepository _workspaceRepository;
    private readonly IIntegrationRepository _integrationRepository;
    private readonly IIntegrationService _integrationService;
    private readonly IKnowledgeRepository _knowledgeRepository;
    private readonly IKnowledgeSourceDocumentService _sourceDocumentService;
    private readonly IReadOnlyDictionary<string, IKnowledgeSourceConnector> _connectors;
    private readonly IAuditRepository? _auditRepository;
    private readonly IWorkspaceNotificationPublisher? _notificationPublisher;

    public KnowledgeSourceService(
        IWorkspaceRepository workspaceRepository,
        IIntegrationRepository integrationRepository,
        IIntegrationService integrationService,
        IKnowledgeRepository knowledgeRepository,
        IKnowledgeSourceDocumentService sourceDocumentService,
        IEnumerable<IKnowledgeSourceConnector> connectors,
        IAuditRepository? auditRepository = null,
        IWorkspaceNotificationPublisher? notificationPublisher = null)
    {
        _workspaceRepository = workspaceRepository;
        _integrationRepository = integrationRepository;
        _integrationService = integrationService;
        _knowledgeRepository = knowledgeRepository;
        _sourceDocumentService = sourceDocumentService;
        _auditRepository = auditRepository;
        _notificationPublisher = notificationPublisher;
        _connectors = connectors.ToDictionary(
            connector => connector.Provider,
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<KnowledgeSourceDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMembershipAsync(userId, workspaceId, cancellationToken);
        var sources = await _knowledgeRepository.ListSourcesAsync(
            workspaceId,
            userId,
            cancellationToken);
        return sources.Select(source => source.ToDto()).ToList();
    }

    public async Task<KnowledgeSourceDto> RegisterNotionPageAsync(
        Guid userId,
        Guid workspaceId,
        string pageId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(pageId, out var notionPageId))
        {
            throw new KnowledgeValidationException("A valid Notion page ID is required.");
        }

        return await RegisterSourceAsync(
            userId,
            workspaceId,
            nameof(IntegrationProvider.Notion),
            notionPageId.ToString("D"),
            cancellationToken);
    }

    public async Task<KnowledgeSourceDto> RegisterSourceAsync(
        Guid userId,
        Guid workspaceId,
        string provider,
        string providerSourceId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        if (!Enum.TryParse<IntegrationProvider>(provider, ignoreCase: true, out var integrationProvider) ||
            !Enum.IsDefined(integrationProvider) ||
            !string.Equals(
                Enum.GetName(integrationProvider),
                provider?.Trim(),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new KnowledgeValidationException("The selected source provider is not supported.");
        }

        var normalizedSourceId = providerSourceId?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedSourceId) ||
            normalizedSourceId.Length > 256 ||
            normalizedSourceId.Any(char.IsControl))
        {
            throw new KnowledgeValidationException("A valid provider source ID is required.");
        }

        if (integrationProvider == IntegrationProvider.Notion)
        {
            if (!Guid.TryParse(normalizedSourceId, out var notionPageId))
            {
                throw new KnowledgeValidationException("A valid Notion page ID is required.");
            }

            normalizedSourceId = notionPageId.ToString("D");
        }

        var providerName = integrationProvider.ToString();
        if (!_connectors.ContainsKey(providerName))
        {
            throw new InvalidOperationException($"{providerName} source synchronization is not configured.");
        }

        var connection = await _integrationRepository.GetForWorkspaceAsync(
            workspaceId,
            integrationProvider,
            cancellationToken);
        if (connection is null ||
            connection.Status != IntegrationStatus.Connected ||
            string.IsNullOrWhiteSpace(connection.AccessTokenEncrypted))
        {
            throw new InvalidOperationException(
                $"Connect a healthy {providerName} integration before registering a source.");
        }
        if (connection.UserId != userId)
        {
            throw new UnauthorizedAccessException(
                $"Only the user who connected {providerName} can register its sources.");
        }

        var connector = _connectors[providerName];
        if (connector.ResolvesSourceIdOnRegistration)
        {
            var accessToken = await _integrationService.GetAccessTokenForSourceSyncAsync(
                workspaceId,
                connection.Id,
                cancellationToken);
            normalizedSourceId = await connector.ResolveSourceIdAsync(
                normalizedSourceId,
                accessToken,
                cancellationToken);
        }

        var existing = await _knowledgeRepository.GetSourceByConnectionAsync(
            connection.Id,
            normalizedSourceId,
            cancellationToken);
        var now = DateTime.UtcNow;
        if (existing is not null)
        {
            existing.IsActive = true;
            existing.Status = KnowledgeSourceStatus.Pending;
            existing.NextSyncAtUtc = now;
            existing.SyncLeaseExpiresAtUtc = null;
            existing.SyncLeaseId = null;
            existing.SyncFailureCount = 0;
            existing.LastError = null;
            existing.UpdatedAt = now;
            await _knowledgeRepository.UpdateSourceAsync(existing, cancellationToken);
            return existing.ToDto();
        }

        var source = new KnowledgeSource
        {
            WorkspaceId = workspaceId,
            UserId = connection.UserId,
            IntegrationConnectionId = connection.Id,
            Provider = providerName,
            ProviderSourceId = normalizedSourceId,
            Name = $"{providerName} source {normalizedSourceId}",
            Status = KnowledgeSourceStatus.Pending,
            IsActive = true,
            NextSyncAtUtc = now,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await _knowledgeRepository.AddSourceAsync(source, cancellationToken);
        return source.ToDto();
    }

    public async Task<KnowledgeSourceDto> RequestSyncAsync(
        Guid userId,
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var source = await _knowledgeRepository.GetSourceByIdAsync(
            workspaceId,
            sourceId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The knowledge source was not found.");
        if (!source.IsActive)
        {
            throw new InvalidOperationException("The source is inactive. Reconnect its integration and register it again.");
        }

        source.Status = KnowledgeSourceStatus.Pending;
        var requestedAt = DateTime.UtcNow;
        source.NextSyncAtUtc = requestedAt;
        source.SyncLeaseExpiresAtUtc = null;
        source.SyncLeaseId = null;
        source.SyncFailureCount = 0;
        source.LastError = null;
        source.UpdatedAt = requestedAt;
        await _knowledgeRepository.UpdateSourceAsync(source, cancellationToken);
        return source.ToDto();
    }

    public async Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var source = await _knowledgeRepository.GetSourceByIdAsync(
            workspaceId,
            sourceId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The knowledge source was not found.");
        Deactivate(
            source,
            KnowledgeSourceStatus.Revoked,
            "The source was disconnected by a workspace administrator.",
            DateTime.UtcNow);
        await _knowledgeRepository.UpdateSourceAsync(source, cancellationToken);
    }

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var source = await _knowledgeRepository.ClaimNextSourceAsync(
            now,
            now.Add(SyncLease),
            cancellationToken);
        if (source is null)
        {
            return false;
        }
        var leaseId = source.SyncLeaseId
            ?? throw new InvalidOperationException("The claimed source has no synchronization lease.");

        try
        {
            await RecordSyncAuditAsync(source, "SyncStarted");
            await PublishSyncNotificationAsync(source);
            if (source.IntegrationConnectionId is not { } connectionId ||
                !_connectors.TryGetValue(source.Provider, out var connector))
            {
                Deactivate(
                    source,
                    KnowledgeSourceStatus.NeedsReauthorization,
                    "The connected integration is unavailable. Reconnect it to resume synchronization.",
                    DateTime.UtcNow);
                await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
                return true;
            }

            var connection = await _integrationRepository.GetByIdAsync(connectionId, cancellationToken);
            if (connection is null ||
                connection.WorkspaceId != source.WorkspaceId ||
                connection.UserId != source.UserId ||
                !Enum.TryParse<IntegrationProvider>(source.Provider, out var sourceProvider) ||
                connection.Provider != sourceProvider ||
                connection.Status != IntegrationStatus.Connected)
            {
                throw new IntegrationCredentialRequiresReauthorizationException(
                    $"The {GetProviderName(source.Provider)} integration is no longer available to the source owner.");
            }

            var accessToken = await _integrationService.GetAccessTokenForSourceSyncAsync(
                source.WorkspaceId,
                connectionId,
                cancellationToken);
            var content = await connector.ReadAsync(
                source.ProviderSourceId,
                accessToken,
                cancellationToken);

            if (!string.Equals(content.RecordId, source.ProviderSourceId, StringComparison.OrdinalIgnoreCase))
            {
                throw new KnowledgeSourceAccessRevokedException(
                    "The provider returned a different source record than the one registered.");
            }

            if (!await IsClaimCurrentAsync(source.Id, leaseId, cancellationToken))
            {
                return true;
            }

            var currentDocument = await _knowledgeRepository.GetCurrentSourceDocumentAsync(
                source.Id,
                content.RecordId,
                cancellationToken);
            // Re-import when the provider content changed, or when the previous import
            // failed (for example an embedding outage) so an unchanged source can recover.
            if (currentDocument is null ||
                currentDocument.Status == KnowledgeDocumentStatus.Failed ||
                currentDocument.ProviderModifiedAtUtc != content.ProviderModifiedAtUtc)
            {
                if (!await IsClaimCurrentAsync(source.Id, leaseId, cancellationToken))
                {
                    return true;
                }

                var stableFileName = $"source-{source.Id:N}.txt";
                await using var text = new MemoryStream(
                    System.Text.Encoding.UTF8.GetBytes(content.Text),
                    writable: false);
                await _sourceDocumentService.UploadSourceDocumentAsync(
                    source.UserId,
                    source.WorkspaceId,
                    source.Id,
                    content.RecordId,
                    content.SourceUri,
                    content.ProviderModifiedAtUtc,
                    stableFileName,
                    text,
                    cancellationToken);
            }

            var completedAt = DateTime.UtcNow;
            source.Name = content.Name;
            source.SourceUri = content.SourceUri;
            source.Status = KnowledgeSourceStatus.Connected;
            source.IsActive = true;
            source.LastSyncedAtUtc = completedAt;
            source.ProviderModifiedAtUtc = content.ProviderModifiedAtUtc;
            source.NextSyncAtUtc = completedAt.Add(SyncInterval);
            source.SyncLeaseExpiresAtUtc = null;
            source.SyncFailureCount = 0;
            source.LastError = null;
            source.UpdatedAt = completedAt;
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            ScheduleRetry(
                source,
                $"{GetProviderName(source.Provider)} synchronization timed out.",
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (IntegrationCredentialRequiresReauthorizationException exception)
        {
            Deactivate(
                source,
                KnowledgeSourceStatus.NeedsReauthorization,
                exception.Message,
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (KnowledgeSourceAccessRevokedException exception)
        {
            Deactivate(
                source,
                KnowledgeSourceStatus.Revoked,
                exception.Message,
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (UnauthorizedAccessException)
        {
            Deactivate(
                source,
                KnowledgeSourceStatus.NeedsReauthorization,
                "The source owner no longer has access to this workspace.",
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (HttpRequestException)
        {
            ScheduleRetry(
                source,
                $"{GetProviderName(source.Provider)} could not be reached.",
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (IOException)
        {
            ScheduleRetry(source, "The source content could not be stored.", DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (JsonException)
        {
            ScheduleRetry(
                source,
                $"{GetProviderName(source.Provider)} returned invalid source data.",
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }
        catch (KnowledgeValidationException exception)
        {
            // Connector validation messages are written for the person who registered the
            // source and contain no credentials, so surface the specific reason.
            MarkSourceError(
                source,
                exception.Message,
                DateTime.UtcNow);
            await CompleteClaimedSourceAsync(source, leaseId, cancellationToken);
        }

        return true;
    }

    private async Task<WorkspaceMember> EnsureWorkspaceMembershipAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken) =>
        await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
        ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

    private async Task EnsureWorkspaceAdministratorAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var membership = await EnsureWorkspaceMembershipAsync(userId, workspaceId, cancellationToken);
        if (!IsAdministrator(membership.Role))
        {
            throw new UnauthorizedAccessException("Only workspace administrators can manage knowledge sources.");
        }
    }

    private static bool IsAdministrator(WorkspaceRole role) =>
        role is WorkspaceRole.Owner or WorkspaceRole.Administrator;

    private static string GetProviderName(string provider) =>
        Enum.TryParse<IntegrationProvider>(provider, out var parsedProvider) &&
        Enum.IsDefined(parsedProvider)
            ? parsedProvider.ToString()
            : "Connected provider";

    private Task<bool> IsClaimCurrentAsync(
        Guid sourceId,
        Guid leaseId,
        CancellationToken cancellationToken) =>
        _knowledgeRepository.IsClaimCurrentAsync(
            sourceId,
            leaseId,
            DateTime.UtcNow,
            cancellationToken);

    private async Task<bool> CompleteClaimedSourceAsync(
        KnowledgeSource source,
        Guid leaseId,
        CancellationToken cancellationToken)
    {
        var completed = await _knowledgeRepository.CompleteClaimedSourceAsync(
            source,
            leaseId,
            DateTime.UtcNow,
            cancellationToken);
        if (completed)
        {
            await RecordSyncAuditAsync(
                source,
                source.Status == KnowledgeSourceStatus.Connected ? "SyncCompleted" : "SyncFailed");
            await PublishSyncNotificationAsync(source);
        }

        return completed;
    }

    private Task RecordSyncAuditAsync(KnowledgeSource source, string action) =>
        _auditRepository?.AddAsync(
            new AuditEvent
            {
                WorkspaceId = source.WorkspaceId,
                ActorUserId = source.UserId,
                EventType = "IntegrationSynchronization",
                Action = action,
                TargetType = "KnowledgeSource",
                TargetResource = source.Id.ToString("D"),
                Provider = source.Provider,
                Operation = "Sync",
                Outcome = source.Status.ToString(),
                FailureClassification = source.Status == KnowledgeSourceStatus.Connected
                    ? null
                    : source.Status.ToString(),
                RedactedDetailsJson = JsonSerializer.Serialize(new
                {
                    status = source.Status.ToString(),
                }),
                CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
                OccurredAtUtc = DateTime.UtcNow,
            },
            CancellationToken.None) ?? Task.CompletedTask;

    private Task PublishSyncNotificationAsync(KnowledgeSource source) =>
        _notificationPublisher?.PublishAsync(
            new WorkspaceNotification(
                source.WorkspaceId,
                "IntegrationSync",
                source.Id,
                source.Status.ToString(),
                DateTime.UtcNow),
            source.UserId,
            notifyWorkspaceAdministrators: true,
            CancellationToken.None) ?? Task.CompletedTask;

    private static void Deactivate(
        KnowledgeSource source,
        KnowledgeSourceStatus status,
        string error,
        DateTime updatedAtUtc)
    {
        source.IsActive = false;
        source.Status = status;
        source.NextSyncAtUtc = null;
        source.SyncLeaseExpiresAtUtc = null;
        source.SyncLeaseId = null;
        source.LastError = error;
        source.UpdatedAt = updatedAtUtc;
    }

    private static void ScheduleRetry(KnowledgeSource source, string error, DateTime nowUtc)
    {
        source.Status = KnowledgeSourceStatus.Error;
        source.SyncFailureCount = Math.Min(source.SyncFailureCount + 1, MaximumSyncFailures);
        var retryScheduled = source.SyncFailureCount < MaximumSyncFailures;
        var retryDelay = TimeSpan.FromMinutes(
            Math.Min(60, RetryBaseInterval.TotalMinutes * Math.Pow(2, source.SyncFailureCount - 1)));
        source.NextSyncAtUtc = retryScheduled ? nowUtc.Add(retryDelay) : null;
        source.SyncLeaseExpiresAtUtc = null;
        source.SyncLeaseId = null;
        source.LastError = retryScheduled
            ? $"{error} A retry has been scheduled."
            : $"{error} The retry limit was reached; request a sync after correcting the issue.";
        source.UpdatedAt = nowUtc;
        ToolMeshTelemetry.RecordIntegrationSyncRetry(retryScheduled ? "scheduled" : "exhausted");
    }

    private static void MarkSourceError(KnowledgeSource source, string error, DateTime nowUtc)
    {
        source.Status = KnowledgeSourceStatus.Error;
        source.NextSyncAtUtc = null;
        source.SyncLeaseExpiresAtUtc = null;
        source.SyncLeaseId = null;
        source.LastError = error;
        source.UpdatedAt = nowUtc;
    }

}

public sealed class KnowledgeSourceAccessRevokedException(string message) : Exception(message);
