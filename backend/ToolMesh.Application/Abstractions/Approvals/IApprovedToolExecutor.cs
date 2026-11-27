using ToolMesh.Application;

namespace ToolMesh.Application.Interfaces;

public interface IApprovedToolExecutor
{
    Task<InvokeMcpToolResult> InvokeApprovedToolAsync(
        Guid userId,
        Guid workspaceId,
        Guid approvalRequestId,
        string provider,
        string riskLevel,
        string toolIdentifier,
        string argumentsJson,
        CancellationToken cancellationToken);
}
