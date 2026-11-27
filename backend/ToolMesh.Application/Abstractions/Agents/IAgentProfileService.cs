using ToolMesh.Application;

namespace ToolMesh.Application.Interfaces;

public interface IAgentProfileService
{
    Task<IReadOnlyList<AgentProfileDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken);

    Task<AgentProfileDto> GetAsync(
        Guid userId,
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken);

    Task<AgentProfileDto> CreateAsync(
        Guid userId,
        Guid workspaceId,
        SaveAgentProfileRequest request,
        CancellationToken cancellationToken);

    Task<AgentProfileDto> UpdateAsync(
        Guid userId,
        Guid workspaceId,
        Guid profileId,
        SaveAgentProfileRequest request,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken);
}
