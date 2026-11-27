namespace ToolMesh.Application.Interfaces;

public interface IWorkspaceOwnershipRepository
{
    Task<bool> TransferOwnershipAsync(
        Guid workspaceId,
        Guid currentOwnerUserId,
        Guid newOwnerUserId,
        CancellationToken cancellationToken);
}
