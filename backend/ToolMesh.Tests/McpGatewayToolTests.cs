using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ToolMesh.API.Controllers;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;

namespace ToolMesh.Tests;

public sealed class McpGatewayToolTests
{
    [Fact]
    public async Task Workspace_summary_returns_only_read_only_summary_for_member()
    {
        var userId = Guid.NewGuid();
        var workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            OwnerId = Guid.NewGuid(),
            Name = "Operations",
        };
        var repository = new WorkspaceRepositoryStub(workspace, userId);
        var tool = CreateTool(repository, userId);

        var result = await tool.GetWorkspaceSummary(workspace.Id.ToString(), CancellationToken.None);
        using var document = JsonDocument.Parse(result);

        Assert.Equal(workspace.Id, document.RootElement.GetProperty("workspaceId").GetGuid());
        Assert.Equal("Operations", document.RootElement.GetProperty("name").GetString());
        Assert.Equal("authorized", document.RootElement.GetProperty("status").GetString());
        Assert.Equal("read-only", document.RootElement.GetProperty("risk").GetString());
    }

    [Fact]
    public async Task Workspace_summary_rejects_authenticated_user_without_membership()
    {
        var userId = Guid.NewGuid();
        var workspace = new Workspace { Id = Guid.NewGuid(), OwnerId = Guid.NewGuid(), Name = "Private" };
        var tool = CreateTool(new WorkspaceRepositoryStub(workspace, null), userId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            tool.GetWorkspaceSummary(workspace.Id.ToString(), CancellationToken.None));
    }

    [Fact]
    public async Task Workspace_summary_rejects_missing_or_invalid_user_identity()
    {
        var workspace = new Workspace { Id = Guid.NewGuid(), OwnerId = Guid.NewGuid(), Name = "Private" };
        var repository = new WorkspaceRepositoryStub(workspace, null);
        var tool = new ToolMeshMcpTools(new HttpContextAccessor(), repository);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            tool.GetWorkspaceSummary(workspace.Id.ToString(), CancellationToken.None));

        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "not-a-guid")],
            authenticationType: "test"));
        var accessor = new HttpContextAccessor { HttpContext = context };
        tool = new ToolMeshMcpTools(accessor, repository);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            tool.GetWorkspaceSummary(workspace.Id.ToString(), CancellationToken.None));
    }

    private static ToolMeshMcpTools CreateTool(IWorkspaceRepository repository, Guid userId)
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            authenticationType: "test"));

        return new ToolMeshMcpTools(new HttpContextAccessor { HttpContext = context }, repository);
    }

    private sealed class WorkspaceRepositoryStub : IWorkspaceRepository
    {
        private readonly Workspace _workspace;
        private readonly Guid? _memberUserId;

        public WorkspaceRepositoryStub(Workspace workspace, Guid? memberUserId)
        {
            _workspace = workspace;
            _memberUserId = memberUserId;
        }

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<Workspace?>(id == _workspace.Id ? _workspace : null);

        public Task<WorkspaceMember?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceMember?>(
                workspaceId == _workspace.Id && userId == _memberUserId
                    ? new WorkspaceMember { WorkspaceId = workspaceId, UserId = userId }
                    : null);

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
