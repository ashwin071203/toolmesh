using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Tests;

public sealed class AgentConversationServiceTests
{
    [Fact]
    public async Task SendAsync_persists_messages_execution_and_completed_step()
    {
        var engine = new FakeExecutionEngine();
        var auditRepository = new AuditRepositoryStub();
        var (service, repository, profile, userId, workspaceId) = CreateService(engine, auditRepository);
        var conversation = await service.CreateAsync(
            userId,
            workspaceId,
            new CreateAgentConversationRequest(profile.Id, null),
            CancellationToken.None);

        var detail = await service.SendAsync(
            userId,
            workspaceId,
            conversation.Conversation.Id,
            "Summarize workspace knowledge",
            CancellationToken.None);

        Assert.Equal(2, detail.Messages.Count);
        Assert.Equal("user", detail.Messages[0].Role);
        Assert.Equal("assistant", detail.Messages[1].Role);
        var execution = Assert.Single(detail.Executions);
        Assert.Equal("Completed", execution.Status);
        Assert.Equal("Agent response", execution.Result);
        var step = Assert.Single(execution.Steps);
        Assert.Equal("Completed", step.Status);
        Assert.Equal("plan", execution.PlanSummaryJson);
        Assert.Null(detail.Conversation.ActiveExecutionId);
        Assert.Equal(2, repository.Messages.Count);
        var startedAudit = Assert.Single(auditRepository.Events);
        Assert.Equal("AgentExecution", startedAudit.EventType);
        Assert.Equal("ExecutionFinished", startedAudit.Action);
        Assert.Equal("Completed", startedAudit.Outcome);
        Assert.Equal(userId, startedAudit.ActorUserId);
        Assert.Equal(profile.Id, startedAudit.AgentProfileId);
        Assert.Equal(execution.Id, startedAudit.ExecutionId);
        Assert.DoesNotContain("Summarize workspace knowledge", startedAudit.RedactedArgumentsJson);
        Assert.DoesNotContain("Agent response", startedAudit.RedactedDetailsJson);

        repository.Executions[execution.Id].Status = "Recoverable";
        repository.Executions[execution.Id].CompletedAtUtc = DateTime.UtcNow;
        repository.Conversations[conversation.Conversation.Id].ActiveExecutionId = null;
        var resumed = await service.ResumeAsync(
            userId,
            workspaceId,
            conversation.Conversation.Id,
            execution.Id,
            CancellationToken.None);

        Assert.Equal("Completed", resumed.Executions[0].Status);
        Assert.Equal("Recovered response", resumed.Executions[0].Result);
        Assert.Single(resumed.Executions[0].Steps);
        Assert.Equal("Completed", resumed.Executions[0].Steps[0].Status);
        Assert.NotNull(engine.LastSavedPlanJson);
        Assert.Equal("Completed", Assert.Single(engine.LastPersistedSteps).Status);
        Assert.Equal(1, repository.Executions[execution.Id].RecoveryAttempts);
        Assert.Equal(3, resumed.Messages.Count);
        Assert.Null(resumed.Conversation.ActiveExecutionId);
        Assert.Equal(2, auditRepository.Events.Count);
        Assert.Equal("ExecutionResumed", auditRepository.Events[1].Action);
        Assert.Equal("Completed", auditRepository.Events[1].Outcome);

        var storedExecution = repository.Executions[execution.Id];
        storedExecution.Status = "Recoverable";
        storedExecution.RecoveryAttempts = AgentExecution.MaximumRecoveryAttempts;
        await Assert.ThrowsAsync<AgentExecutionRecoveryConflictException>(() =>
            service.ResumeAsync(
                userId,
                workspaceId,
                conversation.Conversation.Id,
                execution.Id,
                CancellationToken.None));
    }

    [Fact]
    public async Task GetAsync_does_not_expose_another_users_conversation()
    {
        var (service, repository, profile, userId, workspaceId) = CreateService();
        var conversation = await service.CreateAsync(
            userId,
            workspaceId,
            new CreateAgentConversationRequest(profile.Id, "Private"),
            CancellationToken.None);
        var stored = repository.Conversations[conversation.Conversation.Id];
        stored.UserId = Guid.NewGuid();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetAsync(
                userId,
                workspaceId,
                conversation.Conversation.Id,
                CancellationToken.None));
    }

    [Fact]
    public async Task SendAsync_rejects_duplicate_active_execution()
    {
        var (service, repository, profile, userId, workspaceId) = CreateService();
        var conversation = await service.CreateAsync(
            userId,
            workspaceId,
            new CreateAgentConversationRequest(profile.Id, null),
            CancellationToken.None);
        repository.Conversations[conversation.Conversation.Id].ActiveExecutionId = Guid.NewGuid();

        await Assert.ThrowsAsync<AgentExecutionConflictException>(() =>
            service.SendAsync(
                userId,
                workspaceId,
                conversation.Conversation.Id,
                "Do a second task",
                CancellationToken.None));
    }

    [Fact]
    public async Task SendAsync_records_model_failure_and_releases_conversation()
    {
        var auditRepository = new AuditRepositoryStub();
        var (service, repository, profile, userId, workspaceId) = CreateService(
            new FakeExecutionEngine(throwIOException: true),
            auditRepository);
        var conversation = await service.CreateAsync(
            userId,
            workspaceId,
            new CreateAgentConversationRequest(profile.Id, null),
            CancellationToken.None);

        var detail = await service.SendAsync(
            userId,
            workspaceId,
            conversation.Conversation.Id,
            "Summarize workspace knowledge",
            CancellationToken.None);

        Assert.Equal("Failed", Assert.Single(detail.Executions).Status);
        Assert.Equal("model_unavailable", detail.Executions[0].ErrorCode);
        Assert.Null(detail.Conversation.ActiveExecutionId);
        Assert.Equal("The configured agent model is unavailable.", detail.Messages[1].Content);
        Assert.NotNull(repository.Executions[detail.Executions[0].Id].CompletedAtUtc);
        var auditEvent = Assert.Single(auditRepository.Events);
        Assert.Equal("Failed", auditEvent.Outcome);
        Assert.Equal("model_unavailable", auditEvent.FailureClassification);
        Assert.DoesNotContain("Summarize workspace knowledge", auditEvent.RedactedDetailsJson);
    }

    [Fact]
    public async Task SendAsync_records_client_cancellation_and_releases_conversation()
    {
        var auditRepository = new AuditRepositoryStub();
        var (service, repository, profile, userId, workspaceId) = CreateService(
            new FakeExecutionEngine(throwOperationCanceled: true),
            auditRepository);
        var conversation = await service.CreateAsync(
            userId,
            workspaceId,
            new CreateAgentConversationRequest(profile.Id, null),
            CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var detail = await service.SendAsync(
            userId,
            workspaceId,
            conversation.Conversation.Id,
            "Stop this execution",
            cancellation.Token);

        Assert.Equal("Cancelled", Assert.Single(detail.Executions).Status);
        Assert.Equal("cancelled", detail.Executions[0].ErrorCode);
        Assert.Null(detail.Conversation.ActiveExecutionId);
        Assert.Equal("Cancelled", Assert.Single(auditRepository.Events).Outcome);
        Assert.Equal("cancelled", auditRepository.Events[0].FailureClassification);
        Assert.NotNull(repository.Executions[detail.Executions[0].Id].CompletedAtUtc);
    }

    [Fact]
    public async Task RecoverInterruptedExecutionsAsync_uses_grace_period_and_returns_recovered_count()
    {
        var repository = new ConversationRepositoryStub();
        repository.RecoveredExecutionCount = 2;
        var service = new AgentExecutionRecoveryService(repository);

        var recoveredCount = await service.RecoverInterruptedExecutionsAsync(
            CancellationToken.None);

        Assert.Equal(2, recoveredCount);
        Assert.NotNull(repository.RecoveryStaleBeforeUtc);
        Assert.InRange(
            (DateTime.UtcNow.AddMinutes(-15) - repository.RecoveryStaleBeforeUtc!.Value)
                .Duration(),
            TimeSpan.Zero,
            TimeSpan.FromSeconds(2));
    }

    private static (
        AgentConversationService Service,
        ConversationRepositoryStub Repository,
        AgentProfile Profile,
        Guid UserId,
        Guid WorkspaceId) CreateService(
            IAgentExecutionEngine? engine = null,
            AuditRepositoryStub? auditRepository = null)
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var profile = new AgentProfile
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            CreatedByUserId = userId,
            Name = "Research assistant",
            ModelName = "llama3.2",
        };
        var profiles = new AgentProfileRepositoryStub(profile);
        var repository = new ConversationRepositoryStub();
        var workspaceRepository = new WorkspaceRepositoryStub(workspaceId, userId);
        return (
            new AgentConversationService(
                profiles,
                repository,
                workspaceRepository,
                engine ?? new FakeExecutionEngine(),
                new CredentialProtectorStub(),
                auditRepository ?? new AuditRepositoryStub()),
            repository,
            profile,
            userId,
            workspaceId);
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
            Task.FromResult(0L);

        public Task<IReadOnlyList<AuditEvent>> ListAsync(
            AuditEventFilter filter,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>([]);
    }

    private sealed class FakeExecutionEngine(
        bool throwIOException = false,
        bool throwOperationCanceled = false) : IAgentExecutionEngine
    {
        public string? LastSavedPlanJson { get; private set; }
        public IReadOnlyList<AgentExecutionStep> LastPersistedSteps { get; private set; } = [];

        public async Task<string> ExecuteAsync(
            AgentProfile profile,
            Guid userId,
            Guid workspaceId,
            string task,
            IReadOnlyList<AgentConversationMessage> history,
            Func<AgentExecutionPlan, CancellationToken, Task> planUpdated,
            Func<AgentExecutionStep, CancellationToken, Task> stepUpdated,
            Func<string, CancellationToken, Task> responseChunkUpdated,
            string? savedPlanJson,
            IReadOnlyList<AgentExecutionStep> persistedSteps,
            CancellationToken cancellationToken)
        {
            if (savedPlanJson is not null)
            {
                LastSavedPlanJson = savedPlanJson;
                LastPersistedSteps = persistedSteps;
                await planUpdated(new AgentExecutionPlan("plan", savedPlanJson), cancellationToken);
                await responseChunkUpdated("Recovered response", cancellationToken);
                return "Recovered response";
            }

            if (throwIOException)
            {
                throw new AgentModelUnavailableException("model unavailable");
            }

            if (throwOperationCanceled)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            await planUpdated(
                new AgentExecutionPlan("plan", "{\"steps\":[]}"),
                cancellationToken);
            var step = new AgentExecutionStep
            {
                Sequence = 1,
                OperationType = "knowledge",
                Description = "Retrieve workspace information",
                Status = "Completed",
                ResultSummary = "Evidence",
                CreatedAtUtc = DateTime.UtcNow,
                CompletedAtUtc = DateTime.UtcNow,
            };
            await stepUpdated(step, cancellationToken);
            await responseChunkUpdated("Agent response", cancellationToken);
            return "Agent response";
        }
    }

    private sealed class AgentProfileRepositoryStub(AgentProfile profile) : IAgentProfileRepository
    {
        public Task<IReadOnlyList<AgentProfile>> ListAsync(
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentProfile>>(
                profile.WorkspaceId == workspaceId ? [profile] : []);

        public Task<AgentProfile?> GetAsync(
            Guid workspaceId,
            Guid profileId,
            CancellationToken cancellationToken) =>
            Task.FromResult(profile.WorkspaceId == workspaceId && profile.Id == profileId
                ? profile
                : null);

        public Task AddAsync(AgentProfile item, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateAsync(AgentProfile item, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task DeleteAsync(AgentProfile item, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }

    private sealed class ConversationRepositoryStub : IAgentConversationRepository
    {
        public Dictionary<Guid, AgentConversation> Conversations { get; } = [];
        public Dictionary<Guid, AgentExecution> Executions { get; } = [];
        public List<AgentConversationMessage> Messages { get; } = [];
        public List<AgentExecutionStep> Steps { get; } = [];
        public int RecoveredExecutionCount { get; set; }
        public DateTime? RecoveryStaleBeforeUtc { get; private set; }

        public Task<IReadOnlyList<AgentConversation>> ListAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentConversation>>(
                Conversations.Values.Where(item =>
                    item.WorkspaceId == workspaceId && item.UserId == userId).ToArray());

        public Task<AgentConversation?> GetAsync(
            Guid workspaceId,
            Guid userId,
            Guid conversationId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Conversations.TryGetValue(conversationId, out var item) &&
                item.WorkspaceId == workspaceId &&
                item.UserId == userId
                ? item
                : null);

        public Task<AgentExecution?> GetExecutionAsync(
            Guid conversationId,
            Guid executionId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Executions.TryGetValue(executionId, out var item) &&
                item.ConversationId == conversationId
                ? item
                : null);

        public Task<IReadOnlyList<AgentConversationMessage>> ListMessagesAsync(
            Guid conversationId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentConversationMessage>>(
                Messages.Where(item => item.ConversationId == conversationId)
                    .OrderBy(item => item.CreatedAtUtc)
                    .ToArray());

        public Task<IReadOnlyList<AgentExecution>> ListExecutionsAsync(
            Guid conversationId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentExecution>>(
                Executions.Values.Where(item => item.ConversationId == conversationId)
                    .OrderBy(item => item.CreatedAtUtc)
                    .ToArray());

        public Task<IReadOnlyList<AgentExecutionStep>> ListStepsAsync(
            Guid executionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentExecutionStep>>(
                Steps.Where(item => item.ExecutionId == executionId)
                    .OrderBy(item => item.Sequence)
                    .ToArray());

        public Task AddConversationAsync(
            AgentConversation conversation,
            CancellationToken cancellationToken)
        {
            Conversations.Add(conversation.Id, conversation);
            return Task.CompletedTask;
        }

        public Task DeleteConversationAsync(
            AgentConversation conversation,
            CancellationToken cancellationToken)
        {
            Conversations.Remove(conversation.Id);
            return Task.CompletedTask;
        }

        public Task<bool> TryStartExecutionAsync(
            AgentConversation conversation,
            AgentConversationMessage userMessage,
            AgentExecution execution,
            CancellationToken cancellationToken)
        {
            if (conversation.ActiveExecutionId is not null)
            {
                return Task.FromResult(false);
            }

            conversation.ActiveExecutionId = execution.Id;
            Executions.Add(execution.Id, execution);
            Messages.Add(userMessage);
            return Task.FromResult(true);
        }

        public Task AddMessageAsync(
            AgentConversationMessage message,
            CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }

        public Task UpdateExecutionAsync(
            AgentExecution execution,
            CancellationToken cancellationToken)
        {
            Executions[execution.Id] = execution;
            return Task.CompletedTask;
        }

        public Task AddOrUpdateStepAsync(
            AgentExecutionStep step,
            CancellationToken cancellationToken)
        {
            step.ExecutionId = Executions.Keys.Last();
            Steps.RemoveAll(candidate => candidate.Id == step.Id);
            Steps.Add(step);
            return Task.CompletedTask;
        }

        public Task CompleteExecutionAsync(
            AgentConversation conversation,
            AgentExecution execution,
            AgentConversationMessage assistantMessage,
            CancellationToken cancellationToken)
        {
            conversation.ActiveExecutionId = null;
            conversation.UpdatedAtUtc = DateTime.UtcNow;
            Executions[execution.Id] = execution;
            Messages.Add(assistantMessage);
            return Task.CompletedTask;
        }

        public Task<bool> TryResumeExecutionAsync(
            AgentConversation conversation,
            AgentExecution execution,
            DateTime resumedAtUtc,
            CancellationToken cancellationToken)
        {
            if (conversation.ActiveExecutionId is not null ||
                execution.Status != "Recoverable" ||
                execution.ExecutionPlanEncrypted is null ||
                execution.RecoveryAttempts >= AgentExecution.MaximumRecoveryAttempts ||
                execution.RecoveryAvailableAtUtc > resumedAtUtc)
            {
                return Task.FromResult(false);
            }

            conversation.ActiveExecutionId = execution.Id;
            conversation.UpdatedAtUtc = resumedAtUtc;
            execution.Status = "Planning";
            execution.RecoveryAttempts++;
            execution.StartedAtUtc = resumedAtUtc;
            execution.CompletedAtUtc = null;
            execution.RecoveryAvailableAtUtc = null;
            execution.ErrorCode = null;
            return Task.FromResult(true);
        }

        public Task<int> RecoverInterruptedExecutionsAsync(
            DateTime staleBeforeUtc,
            DateTime recoveredAtUtc,
            CancellationToken cancellationToken)
        {
            RecoveryStaleBeforeUtc = staleBeforeUtc;
            return Task.FromResult(RecoveredExecutionCount);
        }
    }

    private sealed class CredentialProtectorStub : IIntegrationCredentialProtector
    {
        public bool IsConfigured => true;

        public void EnsureConfigured()
        {
        }

        public string Protect(string credential) => $"protected:{credential}";

        public string Unprotect(string protectedCredential) =>
            protectedCredential.StartsWith("protected:", StringComparison.Ordinal)
                ? protectedCredential[10..]
                : throw new System.Security.Cryptography.CryptographicException("Invalid test plan.");
    }

    private sealed class WorkspaceRepositoryStub(Guid workspaceId, Guid userId) : IWorkspaceRepository
    {
        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid requestedWorkspaceId,
            Guid requestedUserId,
            CancellationToken cancellationToken) =>
            Task.FromResult(requestedWorkspaceId == workspaceId && requestedUserId == userId
                ? new WorkspaceMember
                {
                    WorkspaceId = workspaceId,
                    UserId = userId,
                    Role = WorkspaceRole.Member,
                }
                : null);

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid id, string email, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }
}
