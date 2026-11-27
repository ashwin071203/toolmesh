using Microsoft.EntityFrameworkCore;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Approvals;

public sealed class EfApprovalRepository(ToolMeshDbContext dbContext) : IApprovalRepository
{
    public async Task<IReadOnlyList<ApprovalPolicy>> ListPoliciesAsync(
        Guid workspaceId,
        CancellationToken cancellationToken) =>
        await dbContext.ApprovalPolicies
            .AsNoTracking()
            .Where(policy => policy.WorkspaceId == workspaceId)
            .OrderBy(policy => policy.Provider)
            .ThenBy(policy => policy.Operation)
            .ToArrayAsync(cancellationToken);

    public Task<ApprovalPolicy?> GetPolicyAsync(
        Guid workspaceId,
        Guid policyId,
        CancellationToken cancellationToken) =>
        dbContext.ApprovalPolicies.SingleOrDefaultAsync(
            policy => policy.WorkspaceId == workspaceId && policy.Id == policyId,
            cancellationToken);

    public Task<ApprovalPolicy?> FindPolicyAsync(
        Guid workspaceId,
        string provider,
        string operation,
        CancellationToken cancellationToken) =>
        dbContext.ApprovalPolicies.SingleOrDefaultAsync(
            policy =>
                policy.WorkspaceId == workspaceId &&
                policy.Provider == provider &&
                policy.Operation == operation,
            cancellationToken);

    public async Task AddPolicyAsync(
        ApprovalPolicy policy,
        CancellationToken cancellationToken)
    {
        dbContext.ApprovalPolicies.Add(policy);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdatePolicyAsync(
        ApprovalPolicy policy,
        CancellationToken cancellationToken)
    {
        dbContext.ApprovalPolicies.Update(policy);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ApprovalRequest>> ListRequestsAsync(
        Guid workspaceId,
        Guid userId,
        bool includeAll,
        CancellationToken cancellationToken)
    {
        var requests = dbContext.ApprovalRequests
            .AsNoTracking()
            .Include(request => request.Decisions)
            .Where(request => request.WorkspaceId == workspaceId);
        if (!includeAll)
        {
            requests = requests.Where(request => request.RequestedByUserId == userId);
        }

        return await requests
            .OrderByDescending(request => request.CreatedAtUtc)
            .Take(100)
            .ToArrayAsync(cancellationToken);
    }

    public Task<ApprovalRequest?> GetRequestAsync(
        Guid workspaceId,
        Guid requestId,
        CancellationToken cancellationToken) =>
        dbContext.ApprovalRequests
            .Include(request => request.Decisions)
            .SingleOrDefaultAsync(
                request => request.WorkspaceId == workspaceId && request.Id == requestId,
                cancellationToken);

    public async Task AddRequestAsync(
        ApprovalRequest request,
        CancellationToken cancellationToken)
    {
        dbContext.ApprovalRequests.Add(request);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateRequestAsync(
        ApprovalRequest request,
        CancellationToken cancellationToken)
    {
        dbContext.ApprovalRequests.Update(request);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryClaimExecutionAsync(
        Guid workspaceId,
        Guid requestId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var claimed = await dbContext.ApprovalRequests
            .Where(request =>
                request.WorkspaceId == workspaceId &&
                request.Id == requestId &&
                request.Status == "Approved" &&
                request.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(request => request.Status, "Executing"),
                cancellationToken);
        return claimed == 1;
    }

    public async Task AddDecisionAsync(
        ApprovalRequest request,
        ApprovalDecision decision,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken);
        request.Status = decision.Decision;
        request.DecidedAtUtc = decision.DecidedAtUtc;
        // Add through the DbSet: the decision's key is assigned client-side, and adding
        // it via the tracked request's collection made EF issue an UPDATE for a row that
        // did not exist, so every decision failed as a false "already decided" conflict.
        dbContext.ApprovalDecisions.Add(decision);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            throw new ApprovalDecisionConflictException(
                "The approval request has already received a decision.",
                exception);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
