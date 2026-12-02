using ToolMesh.Infrastructure.Agents;

namespace ToolMesh.Tests;

public sealed class AgentKnowledgeUnavailableTests
{
    [Fact]
    public void Unreachable_knowledge_service_is_treated_as_unavailable()
    {
        Assert.True(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new HttpRequestException("Connection refused (localhost:8081)"),
            CancellationToken.None));
    }

    [Fact]
    public void Http_timeout_is_treated_as_unavailable()
    {
        Assert.True(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new TaskCanceledException("The request timed out."),
            CancellationToken.None));
    }

    [Fact]
    public void Caller_cancellation_is_not_treated_as_unavailable()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.False(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new TaskCanceledException(),
            cancellation.Token));
    }

    [Fact]
    public void Other_failures_are_not_treated_as_unavailable()
    {
        Assert.False(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new UnauthorizedAccessException(),
            CancellationToken.None));
    }
}
