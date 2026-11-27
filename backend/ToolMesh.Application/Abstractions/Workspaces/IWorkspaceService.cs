namespace ToolMesh.Application.Interfaces;

public interface IWorkspaceService
{
    Task<WorkspaceSummaryDto> CreateWorkspaceAsync(Guid userId, CreateWorkspaceRequest request, CancellationToken cancellationToken);
    Task<WorkspaceSummaryDto> UpdateWorkspaceAsync(Guid userId, Guid workspaceId, UpdateWorkspaceRequest request, CancellationToken cancellationToken);
    Task<WorkspaceSummaryDto> TransferOwnershipAsync(Guid userId, Guid workspaceId, Guid newOwnerUserId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WorkspaceSummaryDto>> GetWorkspacesAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WorkspaceInvitationDto>> GetPendingInvitationsAsync(Guid userId, CancellationToken cancellationToken);
    Task<WorkspaceDetailDto> GetWorkspaceAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WorkspaceMemberDto>> GetMembersAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken);
    Task<WorkspaceInvitationDto> InviteMemberAsync(Guid userId, Guid workspaceId, InviteMemberRequest request, CancellationToken cancellationToken);
    Task<WorkspaceMemberDto> UpdateMemberRoleAsync(Guid userId, Guid workspaceId, Guid memberUserId, UpdateMemberRoleRequest request, CancellationToken cancellationToken);
    Task RemoveMemberAsync(Guid userId, Guid workspaceId, Guid memberUserId, CancellationToken cancellationToken);
    Task AcceptInvitationAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken);
    Task RejectInvitationAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken);
}
