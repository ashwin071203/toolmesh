using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using System.Text.Encodings.Web;

namespace ToolMesh.Application;

public sealed class WorkspaceService : IWorkspaceService
{
    private readonly IUserRepository _userRepository;
    private readonly IWorkspaceRepository _workspaceRepository;
    private readonly IWorkspaceOwnershipRepository _workspaceOwnershipRepository;
    private readonly IEmailSender _emailSender;
    private readonly AuthFlowOptions _authFlowOptions;

    public WorkspaceService(
        IUserRepository userRepository,
        IWorkspaceRepository workspaceRepository,
        IWorkspaceOwnershipRepository workspaceOwnershipRepository,
        IEmailSender emailSender,
        AuthFlowOptions authFlowOptions)
    {
        _userRepository = userRepository;
        _workspaceRepository = workspaceRepository;
        _workspaceOwnershipRepository = workspaceOwnershipRepository;
        _emailSender = emailSender;
        _authFlowOptions = authFlowOptions;
    }

    public async Task<WorkspaceSummaryDto> CreateWorkspaceAsync(Guid userId, CreateWorkspaceRequest request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Workspace name is required.");
        }

        var workspace = new Workspace
        {
            Name = name,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            OwnerId = user.Id,
            UpdatedAt = DateTime.UtcNow
        };
        workspace.Slug = await BuildUniqueSlugAsync(name, workspace.Id, cancellationToken);

        await _workspaceRepository.AddAsync(workspace, cancellationToken);

        var member = new WorkspaceMember
        {
            WorkspaceId = workspace.Id,
            UserId = user.Id,
            Role = WorkspaceRole.Owner,
            JoinedAt = DateTime.UtcNow
        };

        await _workspaceRepository.AddMemberAsync(member, cancellationToken);

        return new WorkspaceSummaryDto(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            workspace.Description,
            WorkspaceRole.Owner,
            workspace.CreatedAt,
            workspace.UpdatedAt);
    }

    public async Task<WorkspaceSummaryDto> UpdateWorkspaceAsync(
        Guid userId,
        Guid workspaceId,
        UpdateWorkspaceRequest request,
        CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");
        if (!IsAdministrator(membership.Role))
        {
            throw new UnauthorizedAccessException("Only administrators and owners can update workspace settings.");
        }

        var workspace = await _workspaceRepository.GetByIdAsync(workspaceId, cancellationToken)
            ?? throw new InvalidOperationException("Workspace not found.");
        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
        {
            throw new ArgumentException("Workspace name must contain 1 to 120 characters.");
        }

        workspace.Name = name;
        workspace.Slug = await BuildUniqueSlugAsync(name, workspace.Id, cancellationToken);
        workspace.Description = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();
        if (workspace.Description?.Length > 2000)
        {
            throw new ArgumentException("Workspace description cannot exceed 2000 characters.");
        }

        workspace.UpdatedAt = DateTime.UtcNow;
        await _workspaceRepository.UpdateAsync(workspace, cancellationToken);
        return new WorkspaceSummaryDto(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            workspace.Description,
            membership.Role,
            workspace.CreatedAt,
            workspace.UpdatedAt);
    }

    public async Task<WorkspaceSummaryDto> TransferOwnershipAsync(
        Guid userId,
        Guid workspaceId,
        Guid newOwnerUserId,
        CancellationToken cancellationToken)
    {
        var ownerMembership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");
        if (ownerMembership.Role != WorkspaceRole.Owner)
        {
            throw new UnauthorizedAccessException("Only the current owner can transfer workspace ownership.");
        }
        if (newOwnerUserId == userId ||
            await _workspaceRepository.GetMembershipAsync(workspaceId, newOwnerUserId, cancellationToken) is null)
        {
            throw new ArgumentException("The new owner must be another existing workspace member.");
        }

        var workspace = await _workspaceRepository.GetByIdAsync(workspaceId, cancellationToken)
            ?? throw new InvalidOperationException("Workspace not found.");
        if (!await _workspaceOwnershipRepository.TransferOwnershipAsync(
                workspaceId,
                userId,
                newOwnerUserId,
                cancellationToken))
        {
            throw new InvalidOperationException("Workspace ownership changed before the transfer completed.");
        }

        return new WorkspaceSummaryDto(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            workspace.Description,
            WorkspaceRole.Administrator,
            workspace.CreatedAt,
            DateTime.UtcNow);
    }

    public async Task<IReadOnlyList<WorkspaceSummaryDto>> GetWorkspacesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var workspaces = await _workspaceRepository.GetForUserAsync(userId, cancellationToken);
        return workspaces
            .Select(workspace =>
            {
                var membership = workspace.Members.FirstOrDefault(member => member.UserId == userId);
                return new WorkspaceSummaryDto(
                    workspace.Id,
                    workspace.Name,
                    workspace.Slug,
                    workspace.Description,
                    membership?.Role ?? WorkspaceRole.Viewer,
                    workspace.CreatedAt,
                    workspace.UpdatedAt);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<WorkspaceInvitationDto>> GetPendingInvitationsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        var invitations = await _workspaceRepository.GetPendingInvitationsForEmailAsync(user.Email, cancellationToken);

        var now = DateTime.UtcNow;
        var activeInvitations = new List<WorkspaceInvitation>();
        foreach (var invitation in invitations)
        {
            if (invitation.ExpiresAt <= now)
            {
                invitation.Status = InvitationStatus.Expired;
                await _workspaceRepository.UpdateInvitationAsync(invitation, cancellationToken);
                continue;
            }

            activeInvitations.Add(invitation);
        }

        return activeInvitations
            .OrderByDescending(invitation => invitation.CreatedAt)
            .Select(MapInvitation)
            .ToList();
    }

    public async Task<WorkspaceDetailDto> GetWorkspaceAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        var workspace = await _workspaceRepository.GetByIdAsync(workspaceId, cancellationToken)
            ?? throw new InvalidOperationException("Workspace not found.");

        var members = await _workspaceRepository.GetMembersAsync(workspaceId, cancellationToken);

        return new WorkspaceDetailDto(
            workspace.Id,
            workspace.Name,
            workspace.Slug,
            workspace.Description,
            workspace.OwnerId,
            membership.Role,
            workspace.CreatedAt,
            workspace.UpdatedAt,
            members.Select(member =>
            {
                var user = member.User;
                return new WorkspaceMemberDto(
                    user.Id,
                    user.FirstName,
                    user.LastName,
                    user.Email,
                    member.Role,
                    member.JoinedAt);
            }).ToList());
    }

    public async Task<IReadOnlyList<WorkspaceMemberDto>> GetMembersAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        var members = await _workspaceRepository.GetMembersAsync(workspaceId, cancellationToken);

        return members.Select(member => new WorkspaceMemberDto(
            member.UserId,
            member.User.FirstName,
            member.User.LastName,
            member.User.Email,
            member.Role,
            member.JoinedAt)).ToList();
    }

    public async Task<WorkspaceInvitationDto> InviteMemberAsync(Guid userId, Guid workspaceId, InviteMemberRequest request, CancellationToken cancellationToken)
    {
        var actorMembership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        if (!IsAdministrator(actorMembership.Role))
        {
            throw new UnauthorizedAccessException("Only administrators and owners can invite members.");
        }

        var email = request.Email.Trim();
        if (string.IsNullOrWhiteSpace(email) ||
            email.Length > 256 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
        {
            throw new ArgumentException("A valid invited email address is required.");
        }
        if (!Enum.IsDefined(request.Role) || request.Role == WorkspaceRole.Owner)
        {
            throw new ArgumentException("Invitations must use a valid non-owner workspace role.");
        }

        var existingInvitation = await _workspaceRepository.GetPendingInvitationAsync(workspaceId, email, cancellationToken);
        if (existingInvitation is not null)
        {
            if (existingInvitation.ExpiresAt > DateTime.UtcNow)
            {
                await SendInvitationEmailAsync(
                    existingInvitation,
                    actorMembership.User.Email,
                    actorMembership.Workspace.Name,
                    cancellationToken);
                return MapInvitation(existingInvitation);
            }

            existingInvitation.Status = InvitationStatus.Expired;
            await _workspaceRepository.UpdateInvitationAsync(existingInvitation, cancellationToken);
        }

        var user = await _userRepository.GetByEmailAsync(email, cancellationToken);
        if (user is not null)
        {
            var existingMembership = await _workspaceRepository.GetMembershipAsync(workspaceId, user.Id, cancellationToken);
            if (existingMembership is not null)
            {
                throw new InvalidOperationException("This user is already a member of the workspace.");
            }
        }

        var invitation = new WorkspaceInvitation
        {
            WorkspaceId = workspaceId,
            InvitedByUserId = userId,
            Email = email,
            Role = request.Role,
            Token = Guid.NewGuid().ToString("N"),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow,
            Status = InvitationStatus.Pending
        };

        await _workspaceRepository.AddInvitationAsync(invitation, cancellationToken);
        await SendInvitationEmailAsync(
            invitation,
            actorMembership.User.Email,
            actorMembership.Workspace.Name,
            cancellationToken);

        return MapInvitation(invitation);
    }

    public async Task<WorkspaceMemberDto> UpdateMemberRoleAsync(Guid userId, Guid workspaceId, Guid memberUserId, UpdateMemberRoleRequest request, CancellationToken cancellationToken)
    {
        var actorMembership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        if (!IsAdministrator(actorMembership.Role) || userId == memberUserId)
        {
            throw new UnauthorizedAccessException("You do not have permission to change this member role.");
        }
        if (!Enum.IsDefined(request.Role) || request.Role == WorkspaceRole.Owner)
        {
            throw new ArgumentException("Owner role can only be assigned by transferring workspace ownership.");
        }

        var member = await _workspaceRepository.GetMembershipAsync(workspaceId, memberUserId, cancellationToken)
            ?? throw new InvalidOperationException("The member was not found in this workspace.");

        member.Role = request.Role;
        await _workspaceRepository.UpdateMemberAsync(member, cancellationToken);

        return new WorkspaceMemberDto(
            member.UserId,
            member.User.FirstName,
            member.User.LastName,
            member.User.Email,
            member.Role,
            member.JoinedAt);
    }

    public async Task RemoveMemberAsync(Guid userId, Guid workspaceId, Guid memberUserId, CancellationToken cancellationToken)
    {
        var actorMembership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        if (!IsAdministrator(actorMembership.Role))
        {
            throw new UnauthorizedAccessException("You do not have permission to remove members.");
        }

        var memberToRemove = await _workspaceRepository.GetMembershipAsync(workspaceId, memberUserId, cancellationToken)
            ?? throw new InvalidOperationException("This member does not exist in the workspace.");

        if (memberToRemove.Role == WorkspaceRole.Owner)
        {
            throw new InvalidOperationException("The workspace owner cannot be removed.");
        }

        await _workspaceRepository.RemoveMemberAsync(memberToRemove, cancellationToken);
    }

    public async Task AcceptInvitationAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken)
    {
        var invitation = await _workspaceRepository.GetInvitationByIdAsync(invitationId, cancellationToken)
            ?? throw new InvalidOperationException("Invitation not found.");

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("This invitation was not issued to the current user.");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new InvalidOperationException("This invitation is no longer pending.");
        }

        if (DateTime.UtcNow >= invitation.ExpiresAt)
        {
            invitation.Status = InvitationStatus.Expired;
            await _workspaceRepository.UpdateInvitationAsync(invitation, cancellationToken);
            throw new InvalidOperationException("This invitation has expired.");
        }

        var existingMembership = await _workspaceRepository.GetMembershipAsync(invitation.WorkspaceId, user.Id, cancellationToken);
        if (existingMembership is not null)
        {
            invitation.Status = InvitationStatus.Accepted;
            await _workspaceRepository.UpdateInvitationAsync(invitation, cancellationToken);
            return;
        }

        var membership = new WorkspaceMember
        {
            WorkspaceId = invitation.WorkspaceId,
            UserId = user.Id,
            Role = invitation.Role,
            JoinedAt = DateTime.UtcNow
        };

        invitation.Status = InvitationStatus.Accepted;
        await _workspaceRepository.AddMemberAsync(membership, cancellationToken);
        await _workspaceRepository.UpdateInvitationAsync(invitation, cancellationToken);
    }

    public async Task RejectInvitationAsync(Guid userId, Guid invitationId, CancellationToken cancellationToken)
    {
        var invitation = await _workspaceRepository.GetInvitationByIdAsync(invitationId, cancellationToken)
            ?? throw new InvalidOperationException("Invitation not found.");

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");

        if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("This invitation was not issued to the current user.");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new InvalidOperationException("This invitation is no longer pending.");
        }
        if (invitation.ExpiresAt <= DateTime.UtcNow)
        {
            invitation.Status = InvitationStatus.Expired;
            await _workspaceRepository.UpdateInvitationAsync(invitation, cancellationToken);
            throw new InvalidOperationException("This invitation has expired.");
        }

        invitation.Status = InvitationStatus.Rejected;
        await _workspaceRepository.UpdateInvitationAsync(invitation, cancellationToken);
    }

    // Slugs are unique across the platform, but two teams may reasonably pick the
    // same workspace name. Keep the readable slug when it is free; otherwise add a
    // short, stable suffix from the workspace ID instead of failing the request.
    private async Task<string> BuildUniqueSlugAsync(string name, Guid workspaceId, CancellationToken cancellationToken)
    {
        const int maximumSlugLength = 120;
        var slug = BuildSlug(name);
        if (slug.Length > maximumSlugLength)
        {
            slug = slug[..maximumSlugLength].TrimEnd('-');
        }

        if (!await _workspaceRepository.IsSlugTakenAsync(slug, workspaceId, cancellationToken))
        {
            return slug;
        }

        var stem = slug.Length > maximumSlugLength - 9 ? slug[..(maximumSlugLength - 9)].TrimEnd('-') : slug;
        var suffixed = $"{stem}-{workspaceId:N}"[..Math.Min(stem.Length + 7, maximumSlugLength)];
        return await _workspaceRepository.IsSlugTakenAsync(suffixed, workspaceId, cancellationToken)
            ? $"{stem}-{Guid.NewGuid():N}"[..Math.Min(stem.Length + 9, maximumSlugLength)]
            : suffixed;
    }

    private static string BuildSlug(string name)
    {
        var slug = new string(name.Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray());

        slug = slug.Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? "workspace" : slug;
    }

    private static bool IsAdministrator(WorkspaceRole role)
    {
        return role is WorkspaceRole.Owner or WorkspaceRole.Administrator;
    }

    private static WorkspaceInvitationDto MapInvitation(WorkspaceInvitation invitation)
    {
        return new WorkspaceInvitationDto(
            invitation.Id,
            invitation.WorkspaceId,
            invitation.Email,
            invitation.Role,
            invitation.Status.ToString(),
            invitation.ExpiresAt,
            invitation.CreatedAt);
    }

    private async Task SendInvitationEmailAsync(
        WorkspaceInvitation invitation,
        string inviterEmail,
        string workspaceName,
        CancellationToken cancellationToken)
    {
        var link = $"{_authFlowOptions.FrontendBaseUrl.TrimEnd('/')}/?invitation={invitation.Id}";
        var safeWorkspaceName = HtmlEncoder.Default.Encode(workspaceName);
        var safeInviterEmail = HtmlEncoder.Default.Encode(inviterEmail);
        var safeLink = HtmlEncoder.Default.Encode(link);
        var body = $"<p>{safeInviterEmail} invited you to join the ToolMesh workspace " +
                   $"<strong>{safeWorkspaceName}</strong> as {invitation.Role}.</p>" +
                   $"<p><a href=\"{safeLink}\">Open ToolMesh</a>, sign in with {HtmlEncoder.Default.Encode(invitation.Email)}, " +
                   "and accept the pending invitation in the Workspaces panel.</p>" +
                   $"<p>This invitation expires at {invitation.ExpiresAt:O}.</p>";
        await _emailSender.SendAsync(
            invitation.Email,
            "You have been invited to a ToolMesh workspace",
            body,
            cancellationToken);
    }
}
