using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IApprovalRepository
{
    Task<IReadOnlyList<ApprovalPolicy>> ListPoliciesAsync(
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<ApprovalPolicy?> GetPolicyAsync(
        Guid workspaceId,
        Guid policyId,
        CancellationToken cancellationToken);

    Task<ApprovalPolicy?> FindPolicyAsync(
        Guid workspaceId,
        string provider,
        string operation,
        CancellationToken cancellationToken);

    Task AddPolicyAsync(ApprovalPolicy policy, CancellationToken cancellationToken);

    Task UpdatePolicyAsync(ApprovalPolicy policy, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalRequest>> ListRequestsAsync(
        Guid workspaceId,
        Guid userId,
        bool includeAll,
        CancellationToken cancellationToken);

    Task<ApprovalRequest?> GetRequestAsync(
        Guid workspaceId,
        Guid requestId,
        CancellationToken cancellationToken);

    Task AddRequestAsync(ApprovalRequest request, CancellationToken cancellationToken);

    Task UpdateRequestAsync(ApprovalRequest request, CancellationToken cancellationToken);

    Task<bool> TryClaimExecutionAsync(
        Guid workspaceId,
        Guid requestId,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task AddDecisionAsync(ApprovalRequest request, ApprovalDecision decision, CancellationToken cancellationToken);
}
