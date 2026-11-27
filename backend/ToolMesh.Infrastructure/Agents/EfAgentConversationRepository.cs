using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Agents;

public sealed class EfAgentConversationRepository(ToolMeshDbContext dbContext)
    : IAgentConversationRepository
{
    public async Task<IReadOnlyList<AgentConversation>> ListAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken) =>
        await dbContext.AgentConversations
            .AsNoTracking()
            .Where(conversation =>
                conversation.WorkspaceId == workspaceId &&
                conversation.UserId == userId)
            .OrderByDescending(conversation => conversation.UpdatedAtUtc)
            .Take(50)
            .ToArrayAsync(cancellationToken);

    public Task<AgentConversation?> GetAsync(
        Guid workspaceId,
        Guid userId,
        Guid conversationId,
        CancellationToken cancellationToken) =>
        dbContext.AgentConversations.SingleOrDefaultAsync(
            conversation =>
                conversation.WorkspaceId == workspaceId &&
                conversation.UserId == userId &&
                conversation.Id == conversationId,
            cancellationToken);

    public Task<AgentExecution?> GetExecutionAsync(
        Guid conversationId,
        Guid executionId,
        CancellationToken cancellationToken) =>
        dbContext.AgentExecutions.SingleOrDefaultAsync(
            execution =>
                execution.ConversationId == conversationId &&
                execution.Id == executionId,
            cancellationToken);

    public async Task<IReadOnlyList<AgentConversationMessage>> ListMessagesAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var messages = await dbContext.AgentConversationMessages
            .AsNoTracking()
            .Where(message => message.ConversationId == conversationId)
            .OrderByDescending(message => message.CreatedAtUtc)
            .Take(100)
            .ToArrayAsync(cancellationToken);
        Array.Reverse(messages);
        return messages;
    }

    public async Task<IReadOnlyList<AgentExecution>> ListExecutionsAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var executions = await dbContext.AgentExecutions
            .AsNoTracking()
            .Where(execution => execution.ConversationId == conversationId)
            .OrderByDescending(execution => execution.CreatedAtUtc)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        Array.Reverse(executions);
        return executions;
    }

    public async Task<IReadOnlyList<AgentExecutionStep>> ListStepsAsync(
        Guid executionId,
        CancellationToken cancellationToken) =>
        await dbContext.AgentExecutionSteps
            .AsNoTracking()
            .Where(step => step.ExecutionId == executionId)
            .OrderBy(step => step.Sequence)
            .ToArrayAsync(cancellationToken);

    public async Task AddConversationAsync(
        AgentConversation conversation,
        CancellationToken cancellationToken)
    {
        dbContext.AgentConversations.Add(conversation);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteConversationAsync(
        AgentConversation conversation,
        CancellationToken cancellationToken)
    {
        dbContext.AgentConversations.Remove(conversation);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryStartExecutionAsync(
        AgentConversation conversation,
        AgentConversationMessage userMessage,
        AgentExecution execution,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken);
        var claimed = await dbContext.AgentConversations
            .Where(candidate =>
                candidate.Id == conversation.Id &&
                candidate.WorkspaceId == conversation.WorkspaceId &&
                candidate.UserId == conversation.UserId &&
                candidate.ActiveExecutionId == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(candidate => candidate.ActiveExecutionId, execution.Id)
                .SetProperty(candidate => candidate.UpdatedAtUtc, execution.CreatedAtUtc),
                cancellationToken);
        if (claimed == 0)
        {
            return false;
        }

        dbContext.AgentExecutions.Add(execution);
        dbContext.AgentConversationMessages.Add(userMessage);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryResumeExecutionAsync(
        AgentConversation conversation,
        AgentExecution execution,
        DateTime resumedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken);
        var conversationClaimed = await dbContext.AgentConversations
            .Where(candidate =>
                candidate.Id == conversation.Id &&
                candidate.WorkspaceId == conversation.WorkspaceId &&
                candidate.UserId == conversation.UserId &&
                candidate.ActiveExecutionId == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(candidate => candidate.ActiveExecutionId, execution.Id)
                .SetProperty(candidate => candidate.UpdatedAtUtc, resumedAtUtc),
                cancellationToken);
        if (conversationClaimed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var executionClaimed = await dbContext.AgentExecutions
            .Where(candidate =>
                candidate.Id == execution.Id &&
                candidate.ConversationId == conversation.Id &&
                candidate.WorkspaceId == conversation.WorkspaceId &&
                candidate.UserId == conversation.UserId &&
                candidate.Status == "Recoverable" &&
                candidate.ExecutionPlanEncrypted != null &&
                candidate.RecoveryAttempts < AgentExecution.MaximumRecoveryAttempts &&
                (candidate.RecoveryAvailableAtUtc == null ||
                 candidate.RecoveryAvailableAtUtc <= resumedAtUtc))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(candidate => candidate.Status, "Planning")
                .SetProperty(candidate => candidate.ErrorCode, (string?)null)
                .SetProperty(candidate => candidate.StartedAtUtc, resumedAtUtc)
                .SetProperty(candidate => candidate.CompletedAtUtc, (DateTime?)null)
                .SetProperty(candidate => candidate.RecoveryAvailableAtUtc, (DateTime?)null)
                .SetProperty(candidate => candidate.RecoveryAttempts, candidate => candidate.RecoveryAttempts + 1),
                cancellationToken);
        if (executionClaimed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        conversation.ActiveExecutionId = execution.Id;
        conversation.UpdatedAtUtc = resumedAtUtc;
        execution.Status = "Planning";
        execution.ErrorCode = null;
        execution.StartedAtUtc = resumedAtUtc;
        execution.CompletedAtUtc = null;
        execution.RecoveryAvailableAtUtc = null;
        execution.RecoveryAttempts++;
        return true;
    }

    public async Task AddMessageAsync(
        AgentConversationMessage message,
        CancellationToken cancellationToken)
    {
        dbContext.AgentConversationMessages.Add(message);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateExecutionAsync(
        AgentExecution execution,
        CancellationToken cancellationToken)
    {
        dbContext.AgentExecutions.Update(execution);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddOrUpdateStepAsync(
        AgentExecutionStep step,
        CancellationToken cancellationToken)
    {
        if (dbContext.Entry(step).State == EntityState.Detached)
        {
            var existingStep = await dbContext.AgentExecutionSteps.SingleOrDefaultAsync(
                candidate =>
                    candidate.ExecutionId == step.ExecutionId &&
                    candidate.Sequence == step.Sequence,
                cancellationToken);
            if (existingStep is null)
            {
                dbContext.AgentExecutionSteps.Add(step);
            }
            else
            {
                step.Id = existingStep.Id;
                step.CreatedAtUtc = existingStep.CreatedAtUtc;
                dbContext.Entry(existingStep).CurrentValues.SetValues(step);
            }
        }
        else
        {
            dbContext.AgentExecutionSteps.Update(step);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task CompleteExecutionAsync(
        AgentConversation conversation,
        AgentExecution execution,
        AgentConversationMessage assistantMessage,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken);
        execution.CompletedAtUtc ??= DateTime.UtcNow;
        conversation.ActiveExecutionId = null;
        conversation.UpdatedAtUtc = execution.CompletedAtUtc.Value;
        dbContext.AgentExecutions.Update(execution);
        dbContext.AgentConversations.Update(conversation);
        dbContext.AgentConversationMessages.Add(assistantMessage);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> RecoverInterruptedExecutionsAsync(
        DateTime staleBeforeUtc,
        DateTime recoveredAtUtc,
        CancellationToken cancellationToken)
    {
        var staleExecutions = await dbContext.AgentExecutions
            .AsNoTracking()
            .Where(execution =>
                execution.StartedAtUtc < staleBeforeUtc &&
                (execution.Status == "Pending" ||
                 execution.Status == "Planning" ||
                 execution.Status == "Running"))
            .Select(execution => new
            {
                execution.Id,
                execution.ConversationId,
            })
            .ToArrayAsync(cancellationToken);

        var recoveredCount = 0;
        foreach (var staleExecution in staleExecutions)
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                cancellationToken);
            var claimed = await dbContext.AgentExecutions
                .Where(execution =>
                    execution.Id == staleExecution.Id &&
                    execution.StartedAtUtc < staleBeforeUtc &&
                    (execution.Status == "Pending" ||
                     execution.Status == "Planning" ||
                     execution.Status == "Running"))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(execution => execution.Status, "Recoverable")
                    .SetProperty(
                        execution => execution.ErrorCode,
                        execution => execution.ExecutionPlanEncrypted == null
                            ? "recovery_plan_unavailable"
                            : "worker_interrupted")
                    .SetProperty(execution => execution.CompletedAtUtc, recoveredAtUtc),
                    cancellationToken);
            if (claimed == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                continue;
            }

            await dbContext.AgentConversations
                .Where(conversation =>
                    conversation.Id == staleExecution.ConversationId &&
                    conversation.ActiveExecutionId == staleExecution.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(conversation => conversation.ActiveExecutionId, (Guid?)null)
                    .SetProperty(conversation => conversation.UpdatedAtUtc, recoveredAtUtc),
                    cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            recoveredCount++;
        }

        return recoveredCount;
    }
}
