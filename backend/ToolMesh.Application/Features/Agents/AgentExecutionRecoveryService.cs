using ToolMesh.Application.Interfaces;

namespace ToolMesh.Application;

public sealed class AgentExecutionRecoveryService(
    IAgentConversationRepository conversationRepository) : IAgentExecutionRecoveryService
{
    private static readonly TimeSpan RecoveryGracePeriod = TimeSpan.FromMinutes(15);

    public Task<int> RecoverInterruptedExecutionsAsync(CancellationToken cancellationToken)
    {
        var recoveredAtUtc = DateTime.UtcNow;
        return conversationRepository.RecoverInterruptedExecutionsAsync(
            recoveredAtUtc - RecoveryGracePeriod,
            recoveredAtUtc,
            cancellationToken);
    }
}
