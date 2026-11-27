using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure;

public sealed class EfWorkspaceRepository : IWorkspaceRepository, IWorkspaceOwnershipRepository
{
    private readonly ToolMeshDbContext _dbContext;

    public EfWorkspaceRepository(ToolMeshDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<bool> IsSlugTakenAsync(string slug, Guid excludingWorkspaceId, CancellationToken cancellationToken) =>
        _dbContext.Workspaces.AnyAsync(
            workspace => workspace.Slug == slug && workspace.Id != excludingWorkspaceId,
            cancellationToken);

    public async Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.Workspaces
            .Include(workspace => workspace.Owner)
            .Include(workspace => workspace.Members)
            .ThenInclude(member => member.User)
            .FirstOrDefaultAsync(workspace => workspace.Id == id, cancellationToken);
    }

    public async Task<bool> TransferOwnershipAsync(
        Guid workspaceId,
        Guid currentOwnerUserId,
        Guid newOwnerUserId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var workspaceUpdated = await _dbContext.Workspaces
            .Where(workspace => workspace.Id == workspaceId && workspace.OwnerId == currentOwnerUserId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(workspace => workspace.OwnerId, newOwnerUserId)
                    .SetProperty(workspace => workspace.UpdatedAt, now),
                cancellationToken);
        if (workspaceUpdated != 1)
        {
            return false;
        }

        var formerOwnerUpdated = await _dbContext.WorkspaceMembers
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == currentOwnerUserId &&
                member.Role == WorkspaceRole.Owner)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(member => member.Role, WorkspaceRole.Administrator),
                cancellationToken);
        var newOwnerUpdated = await _dbContext.WorkspaceMembers
            .Where(member => member.WorkspaceId == workspaceId && member.UserId == newOwnerUserId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(member => member.Role, WorkspaceRole.Owner),
                cancellationToken);
        if (formerOwnerUpdated != 1 || newOwnerUpdated != 1)
        {
            throw new InvalidOperationException("Workspace ownership could not be transferred safely.");
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await _dbContext.Workspaces
            .Include(workspace => workspace.Members)
            .ThenInclude(member => member.User)
            .Where(workspace => workspace.Members.Any(member => member.UserId == userId))
            .ToListAsync(cancellationToken);
    }

    public async Task<WorkspaceMember?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        return await _dbContext.WorkspaceMembers
            .Include(member => member.User)
            .Include(member => member.Workspace)
            .FirstOrDefaultAsync(member => member.WorkspaceId == workspaceId && member.UserId == userId, cancellationToken);
    }

    public async Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await _dbContext.WorkspaceMembers
            .Include(member => member.User)
            .Include(member => member.Workspace)
            .Where(member => member.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        _dbContext.Workspaces.Add(workspace);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken)
    {
        _dbContext.Workspaces.Update(workspace);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken)
    {
        _dbContext.WorkspaceMembers.Add(member);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken)
    {
        _dbContext.WorkspaceMembers.Update(member);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken)
    {
        _dbContext.WorkspaceMembers.Remove(member);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        return await _dbContext.WorkspaceInvitations
            .Include(invitation => invitation.Workspace)
            .FirstOrDefaultAsync(invitation => invitation.Id == invitationId, cancellationToken);
    }

    public async Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken)
    {
        return await _dbContext.WorkspaceInvitations
            .FirstOrDefaultAsync(invitation =>
                invitation.WorkspaceId == workspaceId &&
                invitation.Email == email &&
                invitation.Status == InvitationStatus.Pending,
                cancellationToken);
    }

    public async Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken)
    {
        return await _dbContext.WorkspaceInvitations
            .Where(invitation => invitation.Email == email && invitation.Status == InvitationStatus.Pending)
            .ToListAsync(cancellationToken);
    }

    public async Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken)
    {
        _dbContext.WorkspaceInvitations.Add(invitation);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken)
    {
        _dbContext.WorkspaceInvitations.Update(invitation);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
