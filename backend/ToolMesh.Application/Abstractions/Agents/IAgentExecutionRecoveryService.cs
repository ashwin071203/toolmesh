namespace ToolMesh.Application.Interfaces;

public interface IAgentExecutionRecoveryService
{
    Task<int> RecoverInterruptedExecutionsAsync(CancellationToken cancellationToken);
}
