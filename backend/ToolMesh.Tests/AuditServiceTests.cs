using Microsoft.EntityFrameworkCore;
using Pgvector.EntityFrameworkCore;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Tests;

public sealed class AuditServiceTests
{
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task Audit_history_is_workspace_scoped_and_available_to_auditors()
    {
        var repository = new AuditRepositoryStub();
        repository.Events.Add(new AuditEvent
        {
            WorkspaceId = WorkspaceId,
            ActorUserId = UserId,
            EventType = "Approval",
            Action = "ApprovalRequested",
            TargetType = "McpOperation",
            Outcome = "Pending",
            CorrelationId = "trace-a",
        });
        repository.Events.Add(new AuditEvent
        {
            WorkspaceId = Guid.NewGuid(),
            EventType = "Approval",
            Action = "ApprovalRequested",
            TargetType = "McpOperation",
            Outcome = "Pending",
            CorrelationId = "trace-b",
        });
        var workspaces = new WorkspaceRepositoryStub();
        workspaces.SetRole(WorkspaceRole.Auditor);
        var service = new AuditService(repository, workspaces);

        var page = await service.ListAsync(
            UserId,
            WorkspaceId,
            new AuditQueryRequest(EventType: "Approval", PageSize: 10),
            CancellationToken.None);

        Assert.Equal(1, page.TotalCount);
        Assert.Single(page.Items);
        Assert.Equal(WorkspaceId, page.Items[0].WorkspaceId);
        Assert.Equal(10, page.PageSize);
    }

    [Fact]
    public async Task Audit_history_rejects_non_auditors_and_invalid_pagination()
    {
        var workspaces = new WorkspaceRepositoryStub();
        workspaces.SetRole(WorkspaceRole.Developer);
        var service = new AuditService(new AuditRepositoryStub(), workspaces);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ListAsync(
            UserId,
            WorkspaceId,
            new AuditQueryRequest(),
            CancellationToken.None));

        workspaces.SetRole(WorkspaceRole.Auditor);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListAsync(
            UserId,
            WorkspaceId,
            new AuditQueryRequest(PageSize: 201),
            CancellationToken.None));

        var options = new DbContextOptionsBuilder<ToolMeshDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=toolmesh;Username=toolmesh;Password=not-used",
                postgres => postgres.UseVector())
            .Options;
        using var dbContext = new ToolMeshDbContext(options);
        var auditEvent = new AuditEvent
        {
            WorkspaceId = WorkspaceId,
            EventType = "Approval",
            Action = "ApprovalRequested",
            TargetType = "McpOperation",
            Outcome = "Pending",
            CorrelationId = "trace-a",
        };
        dbContext.AuditEvents.Attach(auditEvent);
        dbContext.Entry(auditEvent).State = EntityState.Modified;
        var exception = Assert.Throws<InvalidOperationException>(() => dbContext.SaveChanges());
        Assert.Contains("append-only", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Csv_export_quotes_fields_and_rejects_silent_truncation()
    {
        var repository = new AuditRepositoryStub();
        repository.Events.Add(new AuditEvent
        {
            WorkspaceId = WorkspaceId,
            EventType = "Audit,Type",
            Action = "Quoted \"action\"",
            TargetType = "McpOperation",
            TargetResource = "=HYPERLINK(\"unsafe\")",
            Outcome = "Succeeded",
            CorrelationId = "trace-a",
            RedactedDetailsJson = "{\"safe\":true}",
        });
        var workspaces = new WorkspaceRepositoryStub();
        workspaces.SetRole(WorkspaceRole.Administrator);
        var service = new AuditService(repository, workspaces);

        var csv = await service.ExportCsvAsync(
            UserId,
            WorkspaceId,
            new AuditQueryRequest(),
            CancellationToken.None);

        Assert.Contains("\"Audit,Type\"", csv, StringComparison.Ordinal);
        Assert.Contains("\"Quoted \"\"action\"\"\"", csv, StringComparison.Ordinal);
        Assert.Contains("\"'=HYPERLINK(\"\"unsafe\"\")\"", csv, StringComparison.Ordinal);
        Assert.Contains("RedactedDetailsJson", csv, StringComparison.Ordinal);
        var redacted = AuditDataRedactor.RedactJson(
            """{"access_token":"top-secret","items":[{"password":"pw","value":1}]}""");
        Assert.DoesNotContain("top-secret", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("pw", redacted, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", redacted, StringComparison.Ordinal);
        var primitive = AuditDataRedactor.RedactJson("\"secret-value\"");
        Assert.DoesNotContain("secret-value", primitive, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(29)]
    [InlineData(3651)]
    public async Task Audit_retention_rejects_unbounded_or_surprising_policies(int retentionDays)
    {
        var options = new DbContextOptionsBuilder<ToolMeshDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=toolmesh;Username=toolmesh;Password=not-used",
                postgres => postgres.UseVector())
            .Options;
        using var dbContext = new ToolMeshDbContext(options);
        var repository = new EfAuditRepository(dbContext);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.PruneExpiredAsync(retentionDays, CancellationToken.None));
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
            Task.FromResult((long)ApplyFilter(filter).Count());

        public Task<IReadOnlyList<AuditEvent>> ListAsync(
            AuditEventFilter filter,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>(ApplyFilter(filter)
                .OrderByDescending(auditEvent => auditEvent.OccurredAtUtc)
                .ThenByDescending(auditEvent => auditEvent.Id)
                .Skip(offset)
                .Take(limit)
                .ToArray());

        private IEnumerable<AuditEvent> ApplyFilter(AuditEventFilter filter) =>
            Events.Where(auditEvent =>
                auditEvent.WorkspaceId == filter.WorkspaceId &&
                (filter.ActorUserId is null || auditEvent.ActorUserId == filter.ActorUserId) &&
                (filter.EventType is null || auditEvent.EventType == filter.EventType) &&
                (filter.Action is null || auditEvent.Action == filter.Action) &&
                (filter.CorrelationId is null || auditEvent.CorrelationId == filter.CorrelationId) &&
                (filter.FromUtc is null || auditEvent.OccurredAtUtc >= filter.FromUtc) &&
                (filter.ToUtc is null || auditEvent.OccurredAtUtc <= filter.ToUtc));
    }

    private sealed class WorkspaceRepositoryStub : IWorkspaceRepository
    {
        private WorkspaceRole _role;

        public void SetRole(WorkspaceRole role) => _role = role;

        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceMember?>(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = _role,
            });

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<Workspace?>(null);

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Workspace>>([]);

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkspaceMember>>([]);

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceInvitation?>(null);

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(
            Guid workspaceId,
            string email,
            CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceInvitation?>(null);

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(
            string email,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WorkspaceInvitation>>([]);

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
