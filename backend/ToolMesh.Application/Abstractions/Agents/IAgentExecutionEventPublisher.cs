using ToolMesh.Application;

namespace ToolMesh.Application.Interfaces;

public interface IAgentExecutionEventPublisher
{
    Task PublishAsync(AgentExecutionStatusUpdate update, CancellationToken cancellationToken);
    Task PublishResponseChunkAsync(
        AgentExecutionResponseChunk chunk,
        CancellationToken cancellationToken);
}
