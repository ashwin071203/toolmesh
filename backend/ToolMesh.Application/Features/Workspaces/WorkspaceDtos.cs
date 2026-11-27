using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed record CreateWorkspaceRequest(
    string Name,
    string? Description);

/// <summary>Updates the name and description of a workspace.</summary>
public sealed record UpdateWorkspaceRequest(
    string Name,
    string? Description);

/// <summary>Transfers workspace ownership to another existing member.</summary>
public sealed record TransferWorkspaceOwnershipRequest(
    Guid NewOwnerUserId);

public sealed record InviteMemberRequest(
    string Email,
    WorkspaceRole Role);

public sealed record UpdateMemberRoleRequest(
    WorkspaceRole Role);

public sealed record WorkspaceSummaryDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    WorkspaceRole UserRole,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record WorkspaceMemberDto(
    Guid UserId,
    string FirstName,
    string LastName,
    string Email,
    WorkspaceRole Role,
    DateTime JoinedAt);

public sealed record WorkspaceInvitationDto(
    Guid Id,
    Guid WorkspaceId,
    string Email,
    WorkspaceRole Role,
    string Status,
    DateTime ExpiresAt,
    DateTime CreatedAt);

public sealed record WorkspaceDetailDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    Guid OwnerId,
    WorkspaceRole UserRole,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<WorkspaceMemberDto> Members);
