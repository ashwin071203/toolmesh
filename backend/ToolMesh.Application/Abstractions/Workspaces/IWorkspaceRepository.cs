using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IWorkspaceRepository
{
    Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken);
    Task<WorkspaceMember?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken);
    Task AddAsync(Workspace workspace, CancellationToken cancellationToken);

    /// <summary>True when another workspace already uses <paramref name="slug"/>.</summary>
    Task<bool> IsSlugTakenAsync(string slug, Guid excludingWorkspaceId, CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken);
    Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken);
    Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken);
    Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken);
    Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken);
    Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken);
    Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken);
    Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken);
    Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken);
}
