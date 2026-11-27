using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IAgentProfileRepository
{
    Task<IReadOnlyList<AgentProfile>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);
    Task<AgentProfile?> GetAsync(Guid workspaceId, Guid profileId, CancellationToken cancellationToken);
    Task AddAsync(AgentProfile profile, CancellationToken cancellationToken);
    Task UpdateAsync(AgentProfile profile, CancellationToken cancellationToken);
    Task DeleteAsync(AgentProfile profile, CancellationToken cancellationToken);
}
