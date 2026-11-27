using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Agents;

public sealed class EfAgentProfileRepository(ToolMeshDbContext dbContext) : IAgentProfileRepository
{
    public async Task<IReadOnlyList<AgentProfile>> ListAsync(
        Guid workspaceId,
        CancellationToken cancellationToken) =>
        await dbContext.AgentProfiles
            .AsNoTracking()
            .Where(profile => profile.WorkspaceId == workspaceId)
            .OrderBy(profile => profile.Name)
            .ToArrayAsync(cancellationToken);

    public Task<AgentProfile?> GetAsync(
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken) =>
        dbContext.AgentProfiles.SingleOrDefaultAsync(
            profile => profile.WorkspaceId == workspaceId && profile.Id == profileId,
            cancellationToken);

    public async Task AddAsync(AgentProfile profile, CancellationToken cancellationToken)
    {
        dbContext.AgentProfiles.Add(profile);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(AgentProfile profile, CancellationToken cancellationToken)
    {
        dbContext.AgentProfiles.Update(profile);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(AgentProfile profile, CancellationToken cancellationToken)
    {
        dbContext.AgentProfiles.Remove(profile);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
