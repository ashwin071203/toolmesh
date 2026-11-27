using System.Text;
using ToolMesh.Infrastructure.Agents;

namespace ToolMesh.Tests;

public sealed class AgentResponseStreamingTests
{
    [Fact]
    public async Task SafeResponseStreamer_redacts_a_secret_split_across_model_chunks()
    {
        var published = new StringBuilder();
        var streamer = new SemanticKernelAgentExecutionEngine.SafeResponseStreamer(
            (content, _) =>
            {
                published.Append(content);
                return Task.CompletedTask;
            });

        var initialText = new string('x', 180);
        await streamer.AppendAsync(initialText, CancellationToken.None);
        await streamer.AppendAsync(" password : \"super-secret", CancellationToken.None);
        await streamer.AppendAsync("-value\", public continuation", CancellationToken.None);
        await streamer.CompleteAsync(CancellationToken.None);

        var result = published.ToString();
        Assert.Contains(initialText, result, StringComparison.Ordinal);
        Assert.Contains("password=[REDACTED]", result, StringComparison.Ordinal);
        Assert.Contains("public continuation", result, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-value", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Agent_evidence_redacts_and_bounds_tool_results_before_model_context()
    {
        var sensitiveContent = $"password:super-secret {new string('x', 10_000)}";

        var evidence = SemanticKernelAgentExecutionEngine.CreateSafeEvidence(
            2,
            "mcp",
            sensitiveContent);

        Assert.StartsWith("Step 2 (mcp):\n", evidence, StringComparison.Ordinal);
        Assert.Contains("password=[REDACTED]", evidence, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret", evidence, StringComparison.Ordinal);
        Assert.True(
            evidence.Length <= "Step 2 (mcp):\n".Length +
            SemanticKernelAgentExecutionEngine.MaximumToolResultCharacters);
    }
}
