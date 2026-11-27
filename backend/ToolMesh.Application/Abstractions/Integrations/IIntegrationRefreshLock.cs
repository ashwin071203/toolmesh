namespace ToolMesh.Application.Interfaces;

public interface IIntegrationRefreshLock
{
    Task<IAsyncDisposable> AcquireAsync(Guid connectionId, CancellationToken cancellationToken);
}
