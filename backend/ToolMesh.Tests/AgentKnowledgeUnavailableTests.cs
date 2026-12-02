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
    public void Wrapped_transport_failure_from_knowledge_client_is_treated_as_unavailable()
    {
        Assert.True(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new IOException(
                "The configured embeddings service is unavailable.",
                new HttpRequestException("Connection refused (localhost:8081)")),
            CancellationToken.None));
        Assert.True(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new IOException("The configured answer model timed out.", new TaskCanceledException()),
            CancellationToken.None));
    }

    [Fact]
    public void Io_failure_without_transport_cause_is_not_treated_as_unavailable()
    {
        Assert.False(SemanticKernelAgentExecutionEngine.IsKnowledgeServiceUnavailable(
            new IOException("Disk full"),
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
