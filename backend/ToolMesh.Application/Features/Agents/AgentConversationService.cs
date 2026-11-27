using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;
using ToolMesh.Domain;

namespace ToolMesh.Application;

public sealed class AgentConversationService(
    IAgentProfileRepository profileRepository,
    IAgentConversationRepository conversationRepository,
    IWorkspaceRepository workspaceRepository,
    IAgentExecutionEngine executionEngine,
    IIntegrationCredentialProtector credentialProtector,
    IAuditRepository auditRepository,
    IAgentExecutionEventPublisher? eventPublisher = null) : IAgentConversationService
{
    private const int MaximumTaskLength = 2_000;

    public async Task<IReadOnlyList<AgentConversationSummaryDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMemberAsync(userId, workspaceId, cancellationToken);
        var conversations = await conversationRepository.ListAsync(
            workspaceId,
            userId,
            cancellationToken);
        var profiles = await profileRepository.ListAsync(workspaceId, cancellationToken);
        var profileNames = profiles.ToDictionary(profile => profile.Id, profile => profile.Name);

        return conversations
            .Where(conversation => profileNames.ContainsKey(conversation.AgentProfileId))
            .Select(conversation => ToSummary(conversation, profileNames[conversation.AgentProfileId]))
            .ToArray();
    }

    public async Task<AgentConversationDetailDto> CreateAsync(
        Guid userId,
        Guid workspaceId,
        CreateAgentConversationRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMemberAsync(userId, workspaceId, cancellationToken);
        var profile = await GetEnabledProfileAsync(
            workspaceId,
            request.AgentProfileId,
            cancellationToken);
        var title = string.IsNullOrWhiteSpace(request.Title)
            ? profile.Name
            : request.Title.Trim();
        if (title.Length is < 1 or > 200)
        {
            throw new ArgumentException("Conversation title must be between 1 and 200 characters.");
        }

        var now = DateTime.UtcNow;
        var conversation = new AgentConversation
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            AgentProfileId = profile.Id,
            Title = title,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        await conversationRepository.AddConversationAsync(conversation, cancellationToken);
        return await ToDetailAsync(conversation, profile, cancellationToken);
    }

    public async Task<AgentConversationDetailDto> GetAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMemberAsync(userId, workspaceId, cancellationToken);
        var conversation = await GetConversationAsync(
            userId,
            workspaceId,
            conversationId,
            cancellationToken);
        var profile = await GetEnabledProfileAsync(
            workspaceId,
            conversation.AgentProfileId,
            cancellationToken,
            allowDisabled: true);
        return await ToDetailAsync(conversation, profile, cancellationToken);
    }

    public async Task<AgentConversationDetailDto> SendAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        string content,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMemberAsync(userId, workspaceId, cancellationToken);
        var conversation = await GetConversationAsync(
            userId,
            workspaceId,
            conversationId,
            cancellationToken);
        var profile = await GetEnabledProfileAsync(
            workspaceId,
            conversation.AgentProfileId,
            cancellationToken);
        var normalizedContent = content?.Trim() ?? string.Empty;
        if (normalizedContent.Length is < 2 or > MaximumTaskLength)
        {
            throw new ArgumentException(
                $"Message must be between 2 and {MaximumTaskLength} characters.");
        }

        var now = DateTime.UtcNow;
        var execution = new AgentExecution
        {
            ConversationId = conversation.Id,
            WorkspaceId = workspaceId,
            UserId = userId,
            AgentProfileId = profile.Id,
            TaskDescription = normalizedContent,
            Status = "Pending",
            CreatedAtUtc = now,
            StartedAtUtc = now,
        };
        var userMessage = new AgentConversationMessage
        {
            ConversationId = conversation.Id,
            ExecutionId = execution.Id,
            Role = "user",
            Content = normalizedContent,
            CreatedAtUtc = now,
        };
        if (!await conversationRepository.TryStartExecutionAsync(
                conversation,
                userMessage,
                execution,
                cancellationToken))
        {
            throw new AgentExecutionConflictException(
                "This conversation already has an active execution.");
        }

        conversation.ActiveExecutionId = execution.Id;
        conversation.UpdatedAtUtc = now;
        await PublishExecutionUpdateAsync(execution);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(profile.ExecutionTimeoutSeconds));
        var startedTimestamp = Stopwatch.GetTimestamp();

        try
        {
            execution.Status = "Planning";
            await conversationRepository.UpdateExecutionAsync(execution, cancellationToken);
            await PublishExecutionUpdateAsync(execution);
            var history = await conversationRepository.ListMessagesAsync(
                conversation.Id,
                cancellationToken);
            var result = await executionEngine.ExecuteAsync(
                profile,
                userId,
                workspaceId,
                normalizedContent,
                history,
                async (plan, token) =>
                {
                    execution.PlanSummaryJson = plan.SummaryJson;
                    execution.ExecutionPlanEncrypted = credentialProtector.IsConfigured
                        ? credentialProtector.Protect(plan.SerializedPlanJson)
                        : null;
                    execution.Status = "Running";
                    await conversationRepository.UpdateExecutionAsync(execution, token);
                    await PublishExecutionUpdateAsync(execution);
                },
                async (step, token) =>
                {
                    step.ExecutionId = execution.Id;
                    await conversationRepository.AddOrUpdateStepAsync(step, token);
                    await PublishExecutionUpdateAsync(execution);
                },
                (chunk, token) => eventPublisher?.PublishResponseChunkAsync(
                    new AgentExecutionResponseChunk(
                        userId,
                        workspaceId,
                        conversation.Id,
                        execution.Id,
                        chunk),
                    token) ?? Task.CompletedTask,
                null,
                [],
                timeout.Token);

            execution.Status = "Completed";
            execution.Result = Limit(result, 12_000);
            execution.CompletedAtUtc = DateTime.UtcNow;
            var assistantMessage = new AgentConversationMessage
            {
                ConversationId = conversation.Id,
                ExecutionId = execution.Id,
                Role = "assistant",
                Content = execution.Result,
                CreatedAtUtc = execution.CompletedAtUtc.Value,
            };
            await conversationRepository.CompleteExecutionAsync(
                conversation,
                execution,
                assistantMessage,
                cancellationToken);
            await PublishExecutionUpdateAsync(execution);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Cancelled",
                "cancelled",
                CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "TimedOut",
                "timeout",
                CancellationToken.None);
        }
        catch (AgentModelUnavailableException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Failed",
                "model_unavailable",
                CancellationToken.None);
        }
        catch (IOException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Failed",
                "execution_failed",
                CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidDataException or
            InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Failed",
                exception is UnauthorizedAccessException ? "authorization_denied" : "execution_failed",
                CancellationToken.None);
        }
        finally
        {
            ToolMeshTelemetry.RecordAgentExecution(
                execution.Status,
                Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds);
        }

        await RecordExecutionAuditAsync(execution, "ExecutionFinished");
        return await ToDetailAsync(conversation, profile, CancellationToken.None);
    }

    public async Task<AgentConversationDetailDto> ResumeAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        Guid executionId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMemberAsync(userId, workspaceId, cancellationToken);
        var conversation = await GetConversationAsync(
            userId,
            workspaceId,
            conversationId,
            cancellationToken);
        var execution = await conversationRepository.GetExecutionAsync(
            conversationId,
            executionId,
            cancellationToken)
            ?? throw new InvalidOperationException("Agent execution not found.");
        var nowUtc = DateTime.UtcNow;
        if (execution.Status != "Recoverable" ||
            execution.ExecutionPlanEncrypted is null ||
            execution.RecoveryAttempts >= AgentExecution.MaximumRecoveryAttempts ||
            execution.RecoveryAvailableAtUtc > nowUtc)
        {
            throw new AgentExecutionRecoveryConflictException(
                "This execution is not eligible for another recovery attempt.");
        }

        if (!credentialProtector.IsConfigured)
        {
            throw new AgentExecutionRecoveryConflictException(
                "Configure the stable integration credential encryption key before resuming executions.");
        }

        string savedPlanJson;
        try
        {
            savedPlanJson = credentialProtector.Unprotect(execution.ExecutionPlanEncrypted);
        }
        catch (CryptographicException exception)
        {
            throw new AgentExecutionRecoveryConflictException(
                "The stored execution plan cannot be decrypted with the configured key.",
                exception);
        }

        var profile = await GetEnabledProfileAsync(
            workspaceId,
            execution.AgentProfileId,
            cancellationToken);
        var steps = await conversationRepository.ListStepsAsync(execution.Id, cancellationToken);
        var history = await conversationRepository.ListMessagesAsync(
            conversation.Id,
            cancellationToken);
        var resumedAtUtc = DateTime.UtcNow;
        if (!await conversationRepository.TryResumeExecutionAsync(
                conversation,
                execution,
                resumedAtUtc,
                cancellationToken))
        {
            throw new AgentExecutionConflictException(
                "This execution or conversation is already active or has been recovered by another request.");
        }

        ToolMeshTelemetry.RecordAgentRecoveryAttempt(execution.RecoveryAttempts);
        await PublishExecutionUpdateAsync(execution);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(profile.ExecutionTimeoutSeconds));
        var startedTimestamp = Stopwatch.GetTimestamp();

        try
        {
            var result = await executionEngine.ExecuteAsync(
                profile,
                userId,
                workspaceId,
                execution.TaskDescription,
                history,
                async (plan, token) =>
                {
                    execution.PlanSummaryJson = plan.SummaryJson;
                    execution.ExecutionPlanEncrypted = credentialProtector.Protect(plan.SerializedPlanJson);
                    execution.Status = "Running";
                    await conversationRepository.UpdateExecutionAsync(execution, token);
                    await PublishExecutionUpdateAsync(execution);
                },
                async (step, token) =>
                {
                    step.ExecutionId = execution.Id;
                    await conversationRepository.AddOrUpdateStepAsync(step, token);
                    await PublishExecutionUpdateAsync(execution);
                },
                (chunk, token) => eventPublisher?.PublishResponseChunkAsync(
                    new AgentExecutionResponseChunk(
                        userId,
                        workspaceId,
                        conversation.Id,
                        execution.Id,
                        chunk),
                    token) ?? Task.CompletedTask,
                savedPlanJson,
                steps,
                timeout.Token);

            execution.Status = "Completed";
            execution.Result = Limit(result, 12_000);
            execution.RecoveryAvailableAtUtc = null;
            execution.CompletedAtUtc = DateTime.UtcNow;
            var assistantMessage = new AgentConversationMessage
            {
                ConversationId = conversation.Id,
                ExecutionId = execution.Id,
                Role = "assistant",
                Content = execution.Result,
                CreatedAtUtc = execution.CompletedAtUtc.Value,
            };
            await conversationRepository.CompleteExecutionAsync(
                conversation,
                execution,
                assistantMessage,
                CancellationToken.None);
            await PublishExecutionUpdateAsync(execution);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Recoverable",
                "cancelled",
                CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Recoverable",
                "timeout",
                CancellationToken.None);
        }
        catch (AgentModelUnavailableException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Recoverable",
                "model_unavailable",
                CancellationToken.None);
        }
        catch (IOException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Recoverable",
                "execution_failed",
                CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidDataException or
            InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            await FinishFailedExecutionAsync(
                conversation,
                execution,
                "Failed",
                exception is UnauthorizedAccessException ? "authorization_denied" : "execution_failed",
                CancellationToken.None);
        }
        finally
        {
            ToolMeshTelemetry.RecordAgentExecution(
                execution.Status,
                Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds);
        }

        await RecordExecutionAuditAsync(execution, "ExecutionResumed");
        return await ToDetailAsync(conversation, profile, CancellationToken.None);
    }

    public async Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceMemberAsync(userId, workspaceId, cancellationToken);
        var conversation = await GetConversationAsync(
            userId,
            workspaceId,
            conversationId,
            cancellationToken);
        if (conversation.ActiveExecutionId is not null)
        {
            throw new InvalidOperationException("An active conversation cannot be deleted.");
        }

        await conversationRepository.DeleteConversationAsync(conversation, cancellationToken);
    }

    private async Task FinishFailedExecutionAsync(
        AgentConversation conversation,
        AgentExecution execution,
        string status,
        string errorCode,
        CancellationToken cancellationToken)
    {
        execution.Status = status;
        execution.ErrorCode = errorCode;
        if (status == "Recoverable")
        {
            var delaySeconds = 5 * Math.Pow(2, Math.Max(0, execution.RecoveryAttempts - 1));
            execution.RecoveryAvailableAtUtc = DateTime.UtcNow.AddSeconds(delaySeconds);
        }

        execution.CompletedAtUtc = DateTime.UtcNow;
        var assistantMessage = new AgentConversationMessage
        {
            ConversationId = conversation.Id,
            ExecutionId = execution.Id,
            Role = "assistant",
            Content = status == "Cancelled"
                ? "Execution cancelled."
                : status == "TimedOut"
                    ? "Execution timed out."
                    : status == "Recoverable"
                        ? "Execution could not complete. Resume is available from the last saved checkpoint."
                        : errorCode == "model_unavailable"
                            ? "The configured agent model is unavailable."
                            : "Execution failed. Review the execution steps for details.",
            CreatedAtUtc = execution.CompletedAtUtc.Value,
        };
        execution.Result = assistantMessage.Content;
        await conversationRepository.CompleteExecutionAsync(
            conversation,
            execution,
            assistantMessage,
            cancellationToken);
        conversation.ActiveExecutionId = null;
        await PublishExecutionUpdateAsync(execution);
    }

    private Task PublishExecutionUpdateAsync(AgentExecution execution) =>
        eventPublisher?.PublishAsync(
            new AgentExecutionStatusUpdate(
                execution.UserId,
                execution.WorkspaceId,
                execution.ConversationId,
                execution.Id,
                execution.Status,
                DateTime.UtcNow),
            CancellationToken.None) ?? Task.CompletedTask;

    private Task RecordExecutionAuditAsync(AgentExecution execution, string action) =>
        auditRepository.AddAsync(
            new AuditEvent
            {
                WorkspaceId = execution.WorkspaceId,
                ActorUserId = execution.UserId,
                AgentProfileId = execution.AgentProfileId,
                ExecutionId = execution.Id,
                ConversationId = execution.ConversationId,
                EventType = "AgentExecution",
                Action = action,
                TargetType = "AgentExecution",
                TargetResource = execution.Id.ToString("D"),
                Outcome = execution.Status,
                FailureClassification = execution.Status == "Completed"
                    ? null
                    : execution.ErrorCode ?? execution.Status,
                RedactedDetailsJson = JsonSerializer.Serialize(new
                {
                    execution.Status,
                    execution.RecoveryAttempts,
                }),
                CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
                OccurredAtUtc = DateTime.UtcNow,
            },
            CancellationToken.None);

    private async Task<AgentConversation> GetConversationAsync(
        Guid userId,
        Guid workspaceId,
        Guid conversationId,
        CancellationToken cancellationToken) =>
        await conversationRepository.GetAsync(
            workspaceId,
            userId,
            conversationId,
            cancellationToken)
        ?? throw new InvalidOperationException("Agent conversation not found.");

    private async Task<AgentProfile> GetEnabledProfileAsync(
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken,
        bool allowDisabled = false)
    {
        var profile = await profileRepository.GetAsync(workspaceId, profileId, cancellationToken)
            ?? throw new InvalidOperationException("Agent profile not found in this workspace.");
        if (!allowDisabled && !profile.IsEnabled)
        {
            throw new InvalidOperationException("The selected agent profile is disabled.");
        }

        return profile;
    }

    private async Task EnsureWorkspaceMemberAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        if (await workspaceRepository.GetMembershipAsync(
                workspaceId,
                userId,
                cancellationToken) is null)
        {
            throw new UnauthorizedAccessException("You are not a member of this workspace.");
        }
    }

    private async Task<AgentConversationDetailDto> ToDetailAsync(
        AgentConversation conversation,
        AgentProfile profile,
        CancellationToken cancellationToken)
    {
        var messages = await conversationRepository.ListMessagesAsync(
            conversation.Id,
            cancellationToken);
        var executions = await conversationRepository.ListExecutionsAsync(
            conversation.Id,
            cancellationToken);
        var executionDtos = new List<AgentExecutionDto>(executions.Count);
        foreach (var execution in executions)
        {
            var steps = await conversationRepository.ListStepsAsync(
                execution.Id,
                cancellationToken);
            executionDtos.Add(new AgentExecutionDto(
                execution.Id,
                execution.ConversationId,
                execution.TaskDescription,
                execution.Status,
                execution.PlanSummaryJson,
                execution.Result,
                execution.ErrorCode,
                execution.CreatedAtUtc,
                execution.StartedAtUtc,
                execution.CompletedAtUtc,
                execution.Status == "Recoverable" &&
                    execution.ExecutionPlanEncrypted is not null &&
                    execution.RecoveryAttempts < AgentExecution.MaximumRecoveryAttempts &&
                    (execution.RecoveryAvailableAtUtc is null ||
                     execution.RecoveryAvailableAtUtc <= DateTime.UtcNow),
                execution.RecoveryAttempts,
                execution.RecoveryAvailableAtUtc,
                steps.Select(step => new AgentExecutionStepDto(
                    step.Id,
                    step.Sequence,
                    step.OperationType,
                    step.Description,
                    step.ToolName,
                    step.Status,
                    step.ResultSummary,
                    step.ErrorCode,
                    step.CreatedAtUtc,
                    step.CompletedAtUtc)).ToArray()));
        }

        return new AgentConversationDetailDto(
            ToSummary(conversation, profile.Name),
            messages.Select(message => new AgentConversationMessageDto(
                message.Id,
                message.ExecutionId,
                message.Role,
                message.Content,
                message.CreatedAtUtc)).ToArray(),
            executionDtos);
    }

    private static AgentConversationSummaryDto ToSummary(
        AgentConversation conversation,
        string profileName) =>
        new(
            conversation.Id,
            conversation.WorkspaceId,
            conversation.AgentProfileId,
            profileName,
            conversation.Title,
            conversation.ActiveExecutionId,
            conversation.CreatedAtUtc,
            conversation.UpdatedAtUtc);

    private static string Limit(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}

public sealed class AgentExecutionConflictException(string message) : Exception(message);

public sealed class AgentExecutionRecoveryConflictException(
    string message,
    Exception? innerException = null) : Exception(message, innerException);
