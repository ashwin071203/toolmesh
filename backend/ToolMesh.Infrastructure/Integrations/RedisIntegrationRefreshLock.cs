using StackExchange.Redis;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class RedisIntegrationRefreshLock(IConnectionMultiplexer redis) : IIntegrationRefreshLock
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);
    private readonly IDatabase _database = redis.GetDatabase();

    public async Task<IAsyncDisposable> AcquireAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        var key = $"toolmesh:integration-refresh:{connectionId:N}";
        var lockToken = Guid.NewGuid().ToString("N");

        while (!await _database.LockTakeAsync(key, lockToken, LeaseDuration))
        {
            await Task.Delay(RetryInterval, cancellationToken);
        }

        return new LockLease(_database, key, lockToken);
    }

    private sealed class LockLease(IDatabase database, string key, string lockToken) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await database.LockReleaseAsync(key, lockToken);
        }
    }
}
