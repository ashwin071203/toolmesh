using ToolMesh.Application;

namespace ToolMesh.Application.Interfaces;

public interface IApprovalService
{
    Task<IReadOnlyList<ApprovalPolicyDto>> ListPoliciesAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<ApprovalPolicyDto> SavePolicyAsync(
        Guid userId,
        Guid workspaceId,
        Guid? policyId,
        SaveApprovalPolicyRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalRequestDto>> ListRequestsAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<ApprovalRequestDto> RequestAsync(
        Guid userId,
        Guid workspaceId,
        CreateApprovalRequest request,
        CancellationToken cancellationToken);

    Task<ApprovalRequestDto> DecideAsync(
        Guid userId,
        Guid workspaceId,
        Guid requestId,
        DecideApprovalRequest request,
        CancellationToken cancellationToken);

    Task ValidateForExecutionAsync(
        Guid userId,
        Guid workspaceId,
        Guid requestId,
        CreateApprovalRequest currentOperation,
        CancellationToken cancellationToken);

    Task<ApprovalRequestDto> ExecuteAsync(
        Guid userId,
        Guid workspaceId,
        Guid requestId,
        CancellationToken cancellationToken);
}
