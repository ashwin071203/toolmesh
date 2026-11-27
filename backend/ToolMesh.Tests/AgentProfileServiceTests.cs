using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Tests;

public sealed class AgentProfileServiceTests
{
    [Fact]
    public async Task CreateAsync_persists_bounded_profile_for_workspace_administrator()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var profiles = new AgentProfileRepositoryStub();
        var workspaces = new WorkspaceRepositoryStub(
            new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Administrator,
            });
        var service = new AgentProfileService(profiles, workspaces);

        var result = await service.CreateAsync(
            userId,
            workspaceId,
            ValidRequest(),
            CancellationToken.None);

        Assert.Equal(workspaceId, result.WorkspaceId);
        Assert.Equal("ollama", result.ModelProvider);
        Assert.Equal(5, result.MaximumToolCalls);
        Assert.Null(result.AllowedKnowledgeSourceIds);
        Assert.Single(profiles.Profiles);
        Assert.Equal(userId, profiles.Profiles[0].CreatedByUserId);
    }

    [Fact]
    public async Task CreateAsync_rejects_non_ollama_provider_and_unbounded_limits()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var service = new AgentProfileService(
            new AgentProfileRepositoryStub(),
            new WorkspaceRepositoryStub(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Owner,
            }));

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(
                userId,
                workspaceId,
                ValidRequest() with
                {
                    ModelProvider = "unsupported",
                    MaximumToolCalls = 1000,
                },
                CancellationToken.None));

        Assert.Contains("execution limits", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_accepts_configured_openai_compatible_provider()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var profiles = new AgentProfileRepositoryStub();
        var service = new AgentProfileService(
            profiles,
            new WorkspaceRepositoryStub(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Owner,
            }));

        var result = await service.CreateAsync(
            userId,
            workspaceId,
            ValidRequest() with { ModelProvider = "OpenAI-Compatible" },
            CancellationToken.None);

        Assert.Equal("openai-compatible", result.ModelProvider);
        Assert.Equal("openai-compatible", Assert.Single(profiles.Profiles).ModelProvider);
    }

    [Fact]
    public async Task CreateAsync_persists_sorted_knowledge_source_allowlist()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var profiles = new AgentProfileRepositoryStub();
        var service = new AgentProfileService(
            profiles,
            new WorkspaceRepositoryStub(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Owner,
            }));
        var firstSource = Guid.NewGuid();
        var secondSource = Guid.NewGuid();

        var result = await service.CreateAsync(
            userId,
            workspaceId,
            ValidRequest() with
            {
                AllowedKnowledgeSourceIds = [secondSource, firstSource],
            },
            CancellationToken.None);

        Assert.Equal(
            new[] { firstSource, secondSource }.OrderBy(id => id),
            result.AllowedKnowledgeSourceIds);
    }

    [Fact]
    public async Task CreateAsync_denies_non_administrator_members()
    {
        var userId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var service = new AgentProfileService(
            new AgentProfileRepositoryStub(),
            new WorkspaceRepositoryStub(new WorkspaceMember
            {
                WorkspaceId = workspaceId,
                UserId = userId,
                Role = WorkspaceRole.Developer,
            }));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.CreateAsync(userId, workspaceId, ValidRequest(), CancellationToken.None));
    }

    private static SaveAgentProfileRequest ValidRequest() =>
        new(
            "Research assistant",
            "Read-only workspace research",
            "Answer using authorized workspace information.",
            "Ollama",
            "llama3.2",
            0.2,
            2048,
            5,
            5,
            120,
            true);

    private sealed class AgentProfileRepositoryStub : IAgentProfileRepository
    {
        public List<AgentProfile> Profiles { get; } = [];

        public Task<IReadOnlyList<AgentProfile>> ListAsync(
            Guid workspaceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AgentProfile>>(
                Profiles.Where(profile => profile.WorkspaceId == workspaceId).ToArray());

        public Task<AgentProfile?> GetAsync(
            Guid workspaceId,
            Guid profileId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Profiles.SingleOrDefault(
                profile => profile.WorkspaceId == workspaceId && profile.Id == profileId));

        public Task AddAsync(AgentProfile profile, CancellationToken cancellationToken)
        {
            Profiles.Add(profile);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(AgentProfile profile, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task DeleteAsync(AgentProfile profile, CancellationToken cancellationToken)
        {
            Profiles.Remove(profile);
            return Task.CompletedTask;
        }
    }

    private sealed class WorkspaceRepositoryStub(WorkspaceMember? member) : IWorkspaceRepository
    {
        public Task<WorkspaceMember?> GetMembershipAsync(
            Guid workspaceId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(member?.WorkspaceId == workspaceId && member.UserId == userId ? member : null);

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddMemberAsync(WorkspaceMember workspaceMember, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateMemberAsync(WorkspaceMember workspaceMember, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task RemoveMemberAsync(WorkspaceMember workspaceMember, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }
}
