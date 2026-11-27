using System.Text;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Tests;

public sealed class ApprovalServiceTests
{
    [Fact]
    public async Task Request_redacts_nested_secrets_and_members_only_see_their_own_requests()
    {
        var fixture = new Fixture();
        var firstRequest = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        var secondRequest = await fixture.Service.RequestAsync(
            Fixture.OtherMemberId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation() with { TargetResource = "repository/second" },
            CancellationToken.None);

        Assert.Contains("[REDACTED]", firstRequest.ArgumentsRedacted, StringComparison.Ordinal);
        Assert.DoesNotContain("private-value", firstRequest.ArgumentsRedacted, StringComparison.Ordinal);
        Assert.Equal(2, fixture.AuditRepository.Events.Count);
        Assert.DoesNotContain("private-value", fixture.AuditRepository.Events[0].RedactedArgumentsJson, StringComparison.Ordinal);
        Assert.Single(await fixture.Service.ListRequestsAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            CancellationToken.None));
        Assert.Equal(2, (await fixture.Service.ListRequestsAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            CancellationToken.None)).Count);
        Assert.NotEqual(firstRequest.Id, secondRequest.Id);
    }

    [Fact]
    public async Task Approval_lifecycle_publishes_workspace_scoped_status_notifications()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);

        await fixture.Service.DecideAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            approval.Id,
            new DecideApprovalRequest("Approved", null),
            CancellationToken.None);
        var result = await fixture.Service.ExecuteAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            approval.Id,
            CancellationToken.None);

        Assert.Equal("Completed", result.Status);
        Assert.Collection(
            fixture.NotificationPublisher.Notifications,
            pending =>
            {
                Assert.Equal(Fixture.WorkspaceId, pending.WorkspaceId);
                Assert.Equal("ApprovalRequest", pending.EventType);
                Assert.Equal(approval.Id, pending.ResourceId);
                Assert.Equal("Pending", pending.Status);
                Assert.DoesNotContain(
                    "private-value",
                    System.Text.Json.JsonSerializer.Serialize(pending),
                    StringComparison.Ordinal);
            },
            approved =>
            {
                Assert.Equal(Fixture.WorkspaceId, approved.WorkspaceId);
                Assert.Equal(approval.Id, approved.ResourceId);
                Assert.Equal("Approved", approved.Status);
            },
            executing => Assert.Equal("Executing", executing.Status),
            completed => Assert.Equal("Completed", completed.Status));
        Assert.All(
            fixture.NotificationPublisher.RecipientUserIds,
            recipient => Assert.Equal(Fixture.RequesterId, recipient));
        Assert.All(
            fixture.NotificationPublisher.NotifyWorkspaceAdministrators,
            notifyAdministrators => Assert.True(notifyAdministrators));
    }

    [Fact]
    public async Task Requester_cannot_approve_own_operation()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.Service.DecideAsync(
                Fixture.RequesterId,
                Fixture.WorkspaceId,
                approval.Id,
                new DecideApprovalRequest("Approved", null),
                CancellationToken.None));
    }

    [Fact]
    public async Task Approval_is_invalidated_when_policy_changes()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        await fixture.Service.SavePolicyAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            fixture.Policy.Id,
            new SaveApprovalPolicyRequest(
                fixture.Policy.Name,
                fixture.Policy.Provider,
                fixture.Policy.Operation,
                fixture.Policy.MinimumRiskLevel,
                true),
            CancellationToken.None);

        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            fixture.Service.DecideAsync(
                Fixture.AdministratorId,
                Fixture.WorkspaceId,
                approval.Id,
                new DecideApprovalRequest("Approved", null),
                CancellationToken.None));

        Assert.Equal("Invalidated", fixture.ApprovalRepository.Requests.Single().Status);
    }

    [Fact]
    public async Task Execution_requires_the_exact_approved_operation_and_a_current_policy()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        await fixture.Service.DecideAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            approval.Id,
            new DecideApprovalRequest("Approved", null),
            CancellationToken.None);

        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            fixture.Service.ValidateForExecutionAsync(
                Fixture.RequesterId,
                Fixture.WorkspaceId,
                approval.Id,
                Fixture.ValidOperation() with
                {
                    ArgumentsJson = """{"nested":[{"password":"different-value"}]}""",
                },
                CancellationToken.None));
    }

    [Fact]
    public async Task Expired_approval_cannot_authorize_execution()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        var storedRequest = fixture.ApprovalRepository.Requests.Single();
        storedRequest.Status = "Approved";
        storedRequest.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            fixture.Service.ValidateForExecutionAsync(
                Fixture.RequesterId,
                Fixture.WorkspaceId,
                approval.Id,
                Fixture.ValidOperation(),
                CancellationToken.None));
    }

    [Fact]
    public async Task Request_rejects_arguments_that_do_not_match_the_tool_schema()
    {
        var fixture = new Fixture();
        fixture.McpRepository.Tool.InputSchema =
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string"}}}""";

        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.RequestAsync(
                Fixture.RequesterId,
                Fixture.WorkspaceId,
                Fixture.ValidOperation(),
                CancellationToken.None));
    }

    [Fact]
    public async Task Request_rejects_policy_operation_that_does_not_match_the_tool()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.RequestAsync(
                Fixture.RequesterId,
                Fixture.WorkspaceId,
                Fixture.ValidOperation() with { Operation = "repository.delete" },
                CancellationToken.None));
    }

    [Fact]
    public async Task Execute_runs_an_approved_operation_once_and_records_completion()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        await fixture.Service.DecideAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            approval.Id,
            new DecideApprovalRequest("Approved", null),
            CancellationToken.None);

        var completed = await fixture.Service.ExecuteAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            approval.Id,
            CancellationToken.None);

        Assert.Equal("Completed", completed.Status);
        Assert.Equal(1, fixture.ApprovedToolExecutor.InvocationCount);
        Assert.Equal("repository.update", fixture.ApprovedToolExecutor.ToolIdentifier);
        Assert.Contains("private-value", fixture.ApprovedToolExecutor.ArgumentsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_rejects_a_user_other_than_the_original_requester()
    {
        var fixture = new Fixture();
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        await fixture.Service.DecideAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            approval.Id,
            new DecideApprovalRequest("Approved", null),
            CancellationToken.None);

        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            fixture.Service.ExecuteAsync(
                Fixture.OtherMemberId,
                Fixture.WorkspaceId,
                approval.Id,
                CancellationToken.None));

        Assert.Equal(0, fixture.ApprovedToolExecutor.InvocationCount);
        Assert.Equal("Approved", fixture.ApprovalRepository.Requests.Single().Status);
    }

    [Fact]
    public async Task Execute_does_not_retry_an_operation_with_an_unknown_outcome()
    {
        var fixture = new Fixture();
        fixture.ApprovedToolExecutor.Result = new InvokeMcpToolResult(
            "repository.update",
            string.Empty,
            "SensitiveWrite",
            false,
            DateTime.UtcNow);
        var approval = await fixture.Service.RequestAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            Fixture.ValidOperation(),
            CancellationToken.None);
        await fixture.Service.DecideAsync(
            Fixture.AdministratorId,
            Fixture.WorkspaceId,
            approval.Id,
            new DecideApprovalRequest("Approved", null),
            CancellationToken.None);

        var result = await fixture.Service.ExecuteAsync(
            Fixture.RequesterId,
            Fixture.WorkspaceId,
            approval.Id,
            CancellationToken.None);

        Assert.Equal("UnknownOutcome", result.Status);
        await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            fixture.Service.ExecuteAsync(
                Fixture.RequesterId,
                Fixture.WorkspaceId,
                approval.Id,
                CancellationToken.None));
        Assert.Equal(1, fixture.ApprovedToolExecutor.InvocationCount);
    }

    private sealed class Fixture
    {
        public static readonly Guid WorkspaceId = Guid.NewGuid();
        public static readonly Guid RequesterId = Guid.NewGuid();
        public static readonly Guid OtherMemberId = Guid.NewGuid();
        public static readonly Guid AdministratorId = Guid.NewGuid();

        public ApprovalPolicy Policy { get; } = new()
        {
            WorkspaceId = WorkspaceId,
            CreatedByUserId = AdministratorId,
            Name = "Sensitive repository writes",
            Provider = "github",
            Operation = "repository.update",
            MinimumRiskLevel = "High",
            Version = 1,
        };

        public ApprovalRepositoryStub ApprovalRepository { get; }
        public ApprovedToolExecutorStub ApprovedToolExecutor { get; } = new();
        public McpRepositoryStub McpRepository { get; } = new(WorkspaceId);
        public AuditRepositoryStub AuditRepository { get; } = new();
        public WorkspaceNotificationPublisherStub NotificationPublisher { get; } = new();
        public ApprovalService Service { get; }

        public Fixture()
        {
            var workspaces = new WorkspaceRepositoryStub();
            workspaces.Add(RequesterId, WorkspaceRole.Member);
            workspaces.Add(OtherMemberId, WorkspaceRole.Developer);
            workspaces.Add(AdministratorId, WorkspaceRole.Administrator);
            ApprovalRepository = new ApprovalRepositoryStub(Policy);
            Service = new ApprovalService(
                ApprovalRepository,
                workspaces,
                McpRepository,
                new CredentialProtectorStub(),
                ApprovedToolExecutor,
                AuditRepository,
                NotificationPublisher);
        }

        public static CreateApprovalRequest ValidOperation() =>
            new(
                "GitHub",
                "repository.update",
                "repository.update",
                "repository/main",
                "High",
                """{"nested":[{"password":"private-value"}]}""",
                "Update the repository settings.",
                "The user requested a repository update.");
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

    private sealed class AuditRepositoryStub : IAuditRepository
    {
        public List<AuditEvent> Events { get; } = [];

        public Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<long> CountAsync(AuditEventFilter filter, CancellationToken cancellationToken) =>
            Task.FromResult((long)Events.Count(auditEvent => auditEvent.WorkspaceId == filter.WorkspaceId));

        public Task<IReadOnlyList<AuditEvent>> ListAsync(
            AuditEventFilter filter,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>(Events
                .Where(auditEvent => auditEvent.WorkspaceId == filter.WorkspaceId)
                .Skip(offset)
                .Take(limit)
                .ToArray());
    }

    private sealed class ApprovedToolExecutorStub : IApprovedToolExecutor
    {
        public InvokeMcpToolResult Result { get; set; } = new(
            "repository.update",
            """{"updated":true}""",
            "SensitiveWrite",
            true,
            DateTime.UtcNow);
        public int InvocationCount { get; private set; }
        public string ToolIdentifier { get; private set; } = string.Empty;
        public string ArgumentsJson { get; private set; } = string.Empty;

        public Task<InvokeMcpToolResult> InvokeApprovedToolAsync(
            Guid userId,
            Guid workspaceId,
            Guid approvalRequestId,
            string provider,
            string riskLevel,
            string toolIdentifier,
            string argumentsJson,
            CancellationToken cancellationToken)
        {
            InvocationCount++;
            ToolIdentifier = toolIdentifier;
            ArgumentsJson = argumentsJson;
            return Task.FromResult(Result);
        }
    }

    private sealed class ApprovalRepositoryStub(ApprovalPolicy policy) : IApprovalRepository
    {
        public ApprovalPolicy Policy { get; } = policy;
        public List<ApprovalRequest> Requests { get; } = [];

        public Task<IReadOnlyList<ApprovalPolicy>> ListPoliciesAsync(
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ApprovalPolicy>>(
                Policy.WorkspaceId == workspaceId ? [Policy] : []);

        public Task<ApprovalPolicy?> GetPolicyAsync(
            Guid workspaceId,
            Guid policyId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ApprovalPolicy?>(
                Policy.WorkspaceId == workspaceId && Policy.Id == policyId ? Policy : null);

        public Task<ApprovalPolicy?> FindPolicyAsync(
            Guid workspaceId,
            string provider,
            string operation,
            CancellationToken cancellationToken) =>
            Task.FromResult<ApprovalPolicy?>(
                Policy.WorkspaceId == workspaceId &&
                Policy.Provider == provider &&
                Policy.Operation == operation
                    ? Policy
                    : null);

        public Task AddPolicyAsync(ApprovalPolicy candidate, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task UpdatePolicyAsync(ApprovalPolicy candidate, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<ApprovalRequest>> ListRequestsAsync(
            Guid workspaceId,
            Guid userId,
            bool includeAll,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ApprovalRequest>>(Requests
                .Where(request =>
                    request.WorkspaceId == workspaceId &&
                    (includeAll || request.RequestedByUserId == userId))
                .ToArray());

        public Task<ApprovalRequest?> GetRequestAsync(
            Guid workspaceId,
            Guid requestId,
            CancellationToken cancellationToken) =>
            Task.FromResult<ApprovalRequest?>(Requests.SingleOrDefault(
                request => request.WorkspaceId == workspaceId && request.Id == requestId));

        public Task AddRequestAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }

        public Task UpdateRequestAsync(ApprovalRequest request, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<bool> TryClaimExecutionAsync(
            Guid workspaceId,
            Guid requestId,
            DateTime nowUtc,
            CancellationToken cancellationToken)
        {
            var request = Requests.SingleOrDefault(candidate =>
                candidate.WorkspaceId == workspaceId &&
                candidate.Id == requestId &&
                candidate.Status == "Approved" &&
                candidate.ExpiresAtUtc > nowUtc);
            if (request is null)
            {
                return Task.FromResult(false);
            }

            request.Status = "Executing";
            return Task.FromResult(true);
        }

        public Task AddDecisionAsync(
            ApprovalRequest request,
            ApprovalDecision decision,
            CancellationToken cancellationToken)
        {
            if (request.Decisions.Count > 0)
            {
                throw new ApprovalDecisionConflictException("Already decided.");
            }

            request.Status = decision.Decision;
            request.DecidedAtUtc = decision.DecidedAtUtc;
            request.Decisions.Add(decision);
            return Task.CompletedTask;
        }
    }

    private sealed class WorkspaceRepositoryStub : IWorkspaceRepository
    {
        private readonly Dictionary<(Guid WorkspaceId, Guid UserId), WorkspaceMember> _members = [];

        public void Add(Guid userId, WorkspaceRole role) =>
            _members[(Fixture.WorkspaceId, userId)] = new WorkspaceMember
            {
                WorkspaceId = Fixture.WorkspaceId,
                UserId = userId,
                Role = role,
            };

        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(_members.GetValueOrDefault((workspaceId, userId)));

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

    private sealed class McpRepositoryStub(Guid workspaceId) : IMcpGatewayRepository
    {
        public McpTool Tool { get; } = new()
        {
            WorkspaceId = workspaceId,
            ServerId = Guid.NewGuid(),
            Provider = "github",
            ToolName = "repository.update",
            InputSchema = """{"type":"object"}""",
            RiskLevel = McpToolRiskLevel.SensitiveWrite,
            Enabled = true,
        };

        private readonly McpServer _server = new()
        {
            WorkspaceId = workspaceId,
            IsEnabled = true,
            Status = McpServerStatus.Healthy,
        };

        public Task<McpTool?> GetToolByNameAsync(
            Guid requestedWorkspaceId,
            string toolName,
            CancellationToken cancellationToken) =>
            Task.FromResult<McpTool?>(
                requestedWorkspaceId == workspaceId && toolName == Tool.ToolName ? Tool : null);

        public Task<McpServer?> GetServerByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<McpServer?>(id == Tool.ServerId ? _server : null);

        public Task<McpServer?> GetServerByNameAsync(Guid workspaceId, string name, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpServer>> ListServersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpServer>> ListEnabledServersAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddServerAsync(McpServer server, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task UpdateServerAsync(McpServer server, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<McpClient?> GetClientByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<McpClient?> GetClientByClientIdAsync(Guid workspaceId, string clientId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<McpClient?> GetClientByClientIdAsync(string clientId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpClient>> ListClientsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddClientAsync(McpClient client, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task UpdateClientAsync(McpClient client, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddClientCredentialAsync(McpClientCredential credential, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpClientCredential>> GetClientCredentialsAsync(Guid clientId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpTool>> ListToolsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpInvocation>> ListInvocationsAsync(Guid workspaceId, int skip, int take, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<McpDiscoveryRun>> ListDiscoveryRunsAsync(Guid workspaceId, int skip, int take, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddDiscoveryRunAsync(McpDiscoveryRun run, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddInvocationAsync(McpInvocation invocation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task AddToolAsync(McpTool tool, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task UpdateToolAsync(McpTool tool, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CredentialProtectorStub : IIntegrationCredentialProtector
    {
        public bool IsConfigured => true;
        public void EnsureConfigured() { }
        public string Protect(string credential) => Convert.ToBase64String(Encoding.UTF8.GetBytes(credential));
        public string Unprotect(string protectedCredential) =>
            Encoding.UTF8.GetString(Convert.FromBase64String(protectedCredential));
    }
}
