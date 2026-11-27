using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ToolMesh.API.Services;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Tests;

public sealed class McpServerLifecycleHostedServiceTests
{
    [Fact]
    public async Task Transient_dependency_failure_is_retried_without_stopping_the_hosted_service()
    {
        var gateway = DispatchProxy.Create<IMcpGatewayService, TransientGatewayProxy>();
        var proxy = (TransientGatewayProxy)(object)gateway;
        var services = new ServiceCollection();
        services.AddSingleton(gateway);
        await using var provider = services.BuildServiceProvider();
        var hostedService = new McpServerLifecycleHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<McpServerLifecycleHostedService>.Instance);

        await hostedService.StartAsync(CancellationToken.None);
        await proxy.SecondCall.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await hostedService.StopAsync(CancellationToken.None);

        Assert.True(proxy.CallCount >= 2);
    }

    public class TransientGatewayProxy : DispatchProxy
    {
        private int callCount;

        public int CallCount => Volatile.Read(ref callCount);
        public TaskCompletionSource<bool> SecondCall { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IMcpGatewayService.CheckEnabledServersAsync))
            {
                throw new NotSupportedException($"Unexpected MCP gateway call: {targetMethod?.Name}");
            }

            var count = Interlocked.Increment(ref callCount);
            if (count == 1)
            {
                throw new InvalidOperationException(
                    "The database operation failed.",
                    new IOException("PostgreSQL is temporarily unavailable."));
            }

            SecondCall.TrySetResult(true);
            return Task.CompletedTask;
        }
    }
}
