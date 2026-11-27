using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using Pgvector;

namespace ToolMesh.Tests;

public sealed class KnowledgeSourceServiceTests
{
    [Fact]
    public async Task RegisterSourceAsync_registers_a_connected_provider_source_for_its_owner()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var connection = CreateConnection(workspaceId, userId, IntegrationProvider.Gmail);
        var repository = new SourceRepositoryStub();
        var service = CreateService(
            workspaceId,
            userId,
            repository,
            connection,
            [new SourceConnectorStub(nameof(IntegrationProvider.Gmail))]);

        var source = await service.RegisterSourceAsync(
            userId,
            workspaceId,
            "gmail",
            "message_123",
            CancellationToken.None);

        Assert.Equal(nameof(IntegrationProvider.Gmail), source.Provider);
        Assert.Equal("message_123", source.ProviderSourceId);
        Assert.Equal(userId, repository.Sources.Single().UserId);
        Assert.Equal(connection.Id, repository.Sources.Single().IntegrationConnectionId);
    }

    [Fact]
    public async Task RegisterSourceAsync_stores_the_provider_id_resolved_from_user_input()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var connection = CreateConnection(workspaceId, userId, IntegrationProvider.Gmail);
        var repository = new SourceRepositoryStub();
        var service = CreateService(
            workspaceId,
            userId,
            repository,
            connection,
            [new ResolvingConnectorStub()]);

        var source = await service.RegisterSourceAsync(
            userId,
            workspaceId,
            "gmail",
            "<CAJx9@mail.gmail.com>",
            CancellationToken.None);

        Assert.Equal("18d3f2a9c0b1e4f2", source.ProviderSourceId);
        Assert.Equal("18d3f2a9c0b1e4f2", repository.Sources.Single().ProviderSourceId);
    }

    private sealed class ResolvingConnectorStub : IKnowledgeSourceConnector
    {
        public string Provider => nameof(IntegrationProvider.Gmail);
        public bool ResolvesSourceIdOnRegistration => true;

        public Task<string> ResolveSourceIdAsync(
            string providerSourceId,
            string accessToken,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                providerSourceId == "<CAJx9@mail.gmail.com>" && accessToken == "access-token"
                    ? "18d3f2a9c0b1e4f2"
                    : throw new KnowledgeValidationException("unexpected input"));

        public Task<KnowledgeSourceContent> ReadAsync(
            string providerSourceId,
            string accessToken,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task ProcessNextAsync_audits_and_publishes_safe_source_sync_statuses()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var connection = CreateConnection(workspaceId, userId, IntegrationProvider.Gmail);
        var repository = new SourceRepositoryStub();
        var source = new KnowledgeSource
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            IntegrationConnectionId = connection.Id,
            Provider = nameof(IntegrationProvider.Gmail),
            ProviderSourceId = "private-message-id",
            Name = "Private source title",
            IsActive = true,
            Status = KnowledgeSourceStatus.Pending,
            NextSyncAtUtc = DateTime.UtcNow.AddMinutes(-1),
        };
        repository.Sources.Add(source);
        var auditRepository = new AuditRepositoryStub();
        var notificationPublisher = new WorkspaceNotificationPublisherStub();
        var service = CreateService(
            workspaceId,
            userId,
            repository,
            connection,
            [new SourceConnectorStub(nameof(IntegrationProvider.Gmail))],
            auditRepository: auditRepository,
            notificationPublisher: notificationPublisher);

        var processed = await service.ProcessNextAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.Collection(
            auditRepository.Events,
            started =>
            {
                Assert.Equal("IntegrationSynchronization", started.EventType);
                Assert.Equal("SyncStarted", started.Action);
                Assert.Equal("Syncing", started.Outcome);
                Assert.Equal(source.Id.ToString("D"), started.TargetResource);
                Assert.Equal(userId, started.ActorUserId);
                Assert.DoesNotContain("private-message-id", started.RedactedDetailsJson);
                Assert.DoesNotContain("Private source title", started.RedactedDetailsJson);
            },
            completed =>
            {
                Assert.Equal("SyncCompleted", completed.Action);
                Assert.Equal("Connected", completed.Outcome);
            });
        Assert.Collection(
            notificationPublisher.Notifications,
            started => Assert.Equal("Syncing", started.Status),
            completed =>
            {
                Assert.Equal("IntegrationSync", completed.EventType);
                Assert.Equal(source.Id, completed.ResourceId);
                Assert.Equal("Connected", completed.Status);
            });
        Assert.All(notificationPublisher.RecipientUserIds, recipient => Assert.Equal(userId, recipient));
        Assert.All(
            notificationPublisher.NotifyWorkspaceAdministrators,
            notifyAdministrators => Assert.True(notifyAdministrators));
    }

    [Fact]
    public async Task ProcessNextAsync_does_not_store_or_complete_source_after_its_lease_is_invalidated()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var connection = CreateConnection(workspaceId, userId, IntegrationProvider.Gmail);
        var repository = new SourceRepositoryStub();
        var source = new KnowledgeSource
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            IntegrationConnectionId = connection.Id,
            Provider = nameof(IntegrationProvider.Gmail),
            ProviderSourceId = "message_123",
            IsActive = true,
            Status = KnowledgeSourceStatus.Pending,
            NextSyncAtUtc = DateTime.UtcNow.AddMinutes(-1),
        };
        repository.Sources.Add(source);

        KnowledgeSourceService? service = null;
        var connector = new SourceConnectorStub(
            nameof(IntegrationProvider.Gmail),
            async (id, cancellationToken) =>
            {
                await service!.DeleteAsync(userId, workspaceId, source.Id, cancellationToken);
                return new KnowledgeSourceContent(
                    id,
                    "Release status",
                    "https://mail.google.com/mail/u/0/#all/message_123",
                    DateTime.UtcNow,
                    "Deployment completed.");
            });
        var documentService = new SourceDocumentServiceStub();
        service = CreateService(
            workspaceId,
            userId,
            repository,
            connection,
            [connector],
            documentService);

        var processed = await service.ProcessNextAsync(CancellationToken.None);

        Assert.True(processed);
        Assert.False(source.IsActive);
        Assert.Equal(KnowledgeSourceStatus.Revoked, source.Status);
        Assert.Null(source.SyncLeaseId);
        Assert.Equal(0, repository.CompletionCount);
        Assert.Equal(0, documentService.UploadCount);
    }

    [Fact]
    public async Task ProcessNextAsync_caps_transient_sync_retries_and_allows_manual_retry()
    {
        var workspaceId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var connection = CreateConnection(workspaceId, userId, IntegrationProvider.Gmail);
        var repository = new SourceRepositoryStub();
        var source = new KnowledgeSource
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            IntegrationConnectionId = connection.Id,
            Provider = nameof(IntegrationProvider.Gmail),
            ProviderSourceId = "message_123",
            IsActive = true,
            Status = KnowledgeSourceStatus.Pending,
            NextSyncAtUtc = DateTime.UtcNow.AddMinutes(-1),
        };
        repository.Sources.Add(source);
        var service = CreateService(
            workspaceId,
            userId,
            repository,
            connection,
            [new SourceConnectorStub(
                nameof(IntegrationProvider.Gmail),
                (_, _) => throw new HttpRequestException("Temporary provider failure."))]);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            Assert.True(await service.ProcessNextAsync(CancellationToken.None));
            Assert.Equal(attempt, source.SyncFailureCount);
            if (attempt < 5)
            {
                Assert.NotNull(source.NextSyncAtUtc);
                Assert.Contains("retry has been scheduled", source.LastError, StringComparison.Ordinal);
                source.NextSyncAtUtc = DateTime.UtcNow.AddMinutes(-1);
            }
        }

        Assert.Null(source.NextSyncAtUtc);
        Assert.Contains("retry limit was reached", source.LastError, StringComparison.Ordinal);

        await service.RequestSyncAsync(userId, workspaceId, source.Id, CancellationToken.None);

        Assert.Equal(0, source.SyncFailureCount);
        Assert.NotNull(source.NextSyncAtUtc);
    }

    private static IntegrationConnection CreateConnection(
        Guid workspaceId,
        Guid userId,
        IntegrationProvider provider) =>
        new()
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            UserId = userId,
            Provider = provider,
            Status = IntegrationStatus.Connected,
            AccessTokenEncrypted = "encrypted-token",
        };

    private static KnowledgeSourceService CreateService(
        Guid workspaceId,
        Guid userId,
        SourceRepositoryStub repository,
        IntegrationConnection connection,
        IEnumerable<IKnowledgeSourceConnector> connectors,
        SourceDocumentServiceStub? documentService = null,
        IAuditRepository? auditRepository = null,
        IWorkspaceNotificationPublisher? notificationPublisher = null) =>
        new(
            new WorkspaceRepositoryStub(workspaceId, userId),
            new IntegrationRepositoryStub(connection),
            new IntegrationServiceStub(),
            repository,
            documentService ?? new SourceDocumentServiceStub(),
            connectors,
            auditRepository,
            notificationPublisher);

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

    private sealed class WorkspaceNotificationPublisherStub : IWorkspaceNotificationPublisher
    {
        public List<WorkspaceNotification> Notifications { get; } = [];
        public List<Guid> RecipientUserIds { get; } = [];
        public List<bool> NotifyWorkspaceAdministrators { get; } = [];

        public Task PublishAsync(
            WorkspaceNotification notification,
            Guid recipientUserId,
            bool notifyWorkspaceAdministrators,
            CancellationToken cancellationToken)
        {
            Notifications.Add(notification);
            RecipientUserIds.Add(recipientUserId);
            NotifyWorkspaceAdministrators.Add(notifyWorkspaceAdministrators);
            return Task.CompletedTask;
        }
    }

    private sealed class WorkspaceRepositoryStub(Guid workspaceId, Guid userId) : IWorkspaceRepository
    {
        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid requestedWorkspaceId,
            Guid requestedUserId,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                requestedWorkspaceId == workspaceId && requestedUserId == userId
                    ? new WorkspaceMember
                    {
                        WorkspaceId = workspaceId,
                        UserId = userId,
                        Role = WorkspaceRole.Owner,
                    }
                    : null);

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid id, CancellationToken cancellationToken) =>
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

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(
            Guid id,
            string email,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(
            string email,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class IntegrationRepositoryStub(IntegrationConnection connection) : IIntegrationRepository
    {
        public Task<IntegrationConnection?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<IntegrationConnection?>(id == connection.Id ? connection : null);

        public Task<IntegrationConnection?> GetForWorkspaceAsync(
            Guid workspaceId,
            IntegrationProvider provider,
            CancellationToken cancellationToken) =>
            Task.FromResult<IntegrationConnection?>(
                workspaceId == connection.WorkspaceId && provider == connection.Provider ? connection : null);

        public Task<IReadOnlyList<IntegrationConnection>> ListForWorkspaceAsync(
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(IntegrationConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(IntegrationConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RemoveAsync(IntegrationConnection value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class IntegrationServiceStub : IIntegrationService
    {
        public Task<string> GetAccessTokenForSourceSyncAsync(
            Guid workspaceId,
            Guid connectionId,
            CancellationToken cancellationToken) =>
            Task.FromResult("access-token");

        public Task<IReadOnlyList<IntegrationConnectionDto>> ListAsync(
            Guid userId,
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IntegrationConnectionDto> RefreshHealthAsync(
            Guid userId,
            Guid workspaceId,
            Guid connectionId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RemoveAsync(
            Guid userId,
            Guid workspaceId,
            Guid connectionId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class SourceRepositoryStub : IKnowledgeRepository
    {
        public List<KnowledgeSource> Sources { get; } = [];
        public int CompletionCount { get; private set; }

        public Task AddSourceAsync(KnowledgeSource source, CancellationToken cancellationToken)
        {
            Sources.Add(source);
            return Task.CompletedTask;
        }

        public Task<KnowledgeSource?> GetSourceByIdAsync(
            Guid workspaceId,
            Guid sourceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Sources.FirstOrDefault(source =>
                source.WorkspaceId == workspaceId && source.Id == sourceId));

        public Task<KnowledgeSource?> GetSourceByConnectionAsync(
            Guid connectionId,
            string providerSourceId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Sources.FirstOrDefault(source =>
                source.IntegrationConnectionId == connectionId &&
                source.ProviderSourceId == providerSourceId));

        public Task UpdateSourceAsync(KnowledgeSource source, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<KnowledgeSource?> ClaimNextSourceAsync(
            DateTime nowUtc,
            DateTime leaseExpiresAtUtc,
            CancellationToken cancellationToken)
        {
            var source = Sources.FirstOrDefault(item =>
                item.IsActive && item.NextSyncAtUtc <= nowUtc);
            if (source is null)
            {
                return Task.FromResult<KnowledgeSource?>(null);
            }

            source.SyncLeaseId = Guid.NewGuid();
            source.SyncLeaseExpiresAtUtc = leaseExpiresAtUtc;
            source.Status = KnowledgeSourceStatus.Syncing;
            return Task.FromResult<KnowledgeSource?>(Copy(source));
        }

        public Task<bool> IsClaimCurrentAsync(
            Guid sourceId,
            Guid leaseId,
            DateTime nowUtc,
            CancellationToken cancellationToken)
        {
            var source = Sources.FirstOrDefault(item => item.Id == sourceId);
            return Task.FromResult(
                source is
                {
                    IsActive: true,
                    SyncLeaseId: { } activeLease,
                    SyncLeaseExpiresAtUtc: { } expiresAt,
                } &&
                activeLease == leaseId &&
                expiresAt > nowUtc);
        }

        public Task<bool> CompleteClaimedSourceAsync(
            KnowledgeSource source,
            Guid leaseId,
            DateTime nowUtc,
            CancellationToken cancellationToken)
        {
            var stored = Sources.FirstOrDefault(item => item.Id == source.Id);
            if (stored is null || !stored.IsActive ||
                stored.SyncLeaseId != leaseId ||
                stored.SyncLeaseExpiresAtUtc is not { } expiresAt ||
                expiresAt <= nowUtc)
            {
                return Task.FromResult(false);
            }

            CompletionCount++;
            stored.Name = source.Name;
            stored.SourceUri = source.SourceUri;
            stored.Status = source.Status;
            stored.IsActive = source.IsActive;
            stored.LastSyncedAtUtc = source.LastSyncedAtUtc;
            stored.ProviderModifiedAtUtc = source.ProviderModifiedAtUtc;
            stored.NextSyncAtUtc = source.NextSyncAtUtc;
            stored.SyncLeaseExpiresAtUtc = null;
            stored.SyncLeaseId = null;
            stored.SyncFailureCount = source.SyncFailureCount;
            stored.LastError = source.LastError;
            stored.UpdatedAt = source.UpdatedAt;
            return Task.FromResult(true);
        }

        public Task<KnowledgeDocument?> GetCurrentSourceDocumentAsync(
            Guid sourceId,
            string sourceRecordId,
            CancellationToken cancellationToken) =>
            Task.FromResult<KnowledgeDocument?>(null);

        public Task<IReadOnlyList<KnowledgeSource>> ListSourcesAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<KnowledgeSource>>(
                Sources.Where(source =>
                    source.WorkspaceId == workspaceId && source.UserId == userId).ToArray());

        public Task DeactivateSourcesForIntegrationAsync(
            Guid connectionId,
            DateTime updatedAtUtc,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddDocumentAsync(
            KnowledgeDocument document,
            KnowledgeIngestionJob ingestionJob,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<KnowledgeDocument>> ListDocumentsAsync(
            Guid workspaceId,
            Guid userId,
            bool includePrivateDocuments,
            string? category,
            int skip,
            int take,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<KnowledgeDocument?> GetDocumentByIdAsync(
            Guid workspaceId,
            Guid documentId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task QueueReindexAsync(
            Guid workspaceId,
            Guid documentId,
            DateTime queuedAtUtc,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteDocumentAsync(
            Guid workspaceId,
            Guid documentId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<KnowledgeSearchHit>> SearchAsync(
            Guid workspaceId,
            Guid userId,
            bool includePrivateDocuments,
            string query,
            string? category,
            int limit,
            CancellationToken cancellationToken,
            IReadOnlyCollection<Guid>? sourceIds = null) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<KnowledgeSearchHit>> SearchSemanticAsync(
            Guid workspaceId,
            Guid userId,
            bool includePrivateDocuments,
            Vector queryEmbedding,
            string? category,
            int limit,
            CancellationToken cancellationToken,
            IReadOnlyCollection<Guid>? sourceIds = null) =>
            throw new NotSupportedException();

        public Task<KnowledgeIngestionJob?> ClaimNextJobAsync(
            DateTime nowUtc,
            DateTime leaseExpiresAtUtc,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<(long Ingestion, long Sources)> GetQueueDepthsAsync(
            DateTime nowUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult((0L, 0L));

        public Task CompleteJobAsync(
            Guid jobId,
            IReadOnlyList<KnowledgeDocumentChunk> chunks,
            DateTime indexedAtUtc,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task FailJobAsync(
            Guid jobId,
            string safeError,
            DateTime? retryAtUtc,
            int maximumAttempts,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private static KnowledgeSource Copy(KnowledgeSource source) =>
            new()
            {
                Id = source.Id,
                WorkspaceId = source.WorkspaceId,
                UserId = source.UserId,
                IntegrationConnectionId = source.IntegrationConnectionId,
                Provider = source.Provider,
                ProviderSourceId = source.ProviderSourceId,
                Name = source.Name,
                SourceUri = source.SourceUri,
                Status = source.Status,
                IsActive = source.IsActive,
                LastSyncedAtUtc = source.LastSyncedAtUtc,
                ProviderModifiedAtUtc = source.ProviderModifiedAtUtc,
                NextSyncAtUtc = source.NextSyncAtUtc,
                SyncLeaseExpiresAtUtc = source.SyncLeaseExpiresAtUtc,
                SyncLeaseId = source.SyncLeaseId,
                SyncFailureCount = source.SyncFailureCount,
                LastError = source.LastError,
                CreatedAt = source.CreatedAt,
                UpdatedAt = source.UpdatedAt,
            };
    }

    private sealed class SourceConnectorStub(
        string provider,
        Func<string, CancellationToken, Task<KnowledgeSourceContent>>? read = null)
        : IKnowledgeSourceConnector
    {
        public string Provider => provider;

        public Task<KnowledgeSourceContent> ReadAsync(
            string providerSourceId,
            string accessToken,
            CancellationToken cancellationToken) =>
            read is null
                ? Task.FromResult(new KnowledgeSourceContent(
                    providerSourceId,
                    "Source",
                    "https://example.com/source",
                    DateTime.UtcNow,
                    "Source text"))
                : read(providerSourceId, cancellationToken);
    }

    private sealed class SourceDocumentServiceStub : IKnowledgeSourceDocumentService
    {
        public int UploadCount { get; private set; }

        public Task<KnowledgeDocumentDto> UploadSourceDocumentAsync(
            Guid userId,
            Guid workspaceId,
            Guid sourceId,
            string sourceRecordId,
            string sourceUri,
            DateTime? providerModifiedAtUtc,
            string fileName,
            Stream content,
            CancellationToken cancellationToken)
        {
            UploadCount++;
            return Task.FromResult(new KnowledgeDocumentDto(
                Guid.NewGuid(),
                workspaceId,
                fileName,
                "General",
                1,
                true,
                true,
                "text/plain",
                content.Length,
                "Pending",
                null,
                DateTime.UtcNow,
                null,
                sourceUri));
        }
    }
}
