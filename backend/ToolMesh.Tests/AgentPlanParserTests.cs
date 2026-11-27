using ToolMesh.Application;

namespace ToolMesh.Tests;

public sealed class AgentPlanParserTests
{
    [Fact]
    public void Parse_accepts_bounded_knowledge_and_allowlisted_tool_steps()
    {
        var plan = AgentPlanParser.Parse(
            """
            {"steps":[
              {"operationType":"knowledge","description":"Find policy","query":"What is the policy?"},
              {"operationType":"mcp","description":"Read workspace summary","toolName":"workspace.summary","arguments":{"workspaceId":"123"}}
            ]}
            """,
            3,
            1,
            new HashSet<string>(["workspace.summary"], StringComparer.Ordinal),
            new HashSet<string>(["workspace.summary"], StringComparer.Ordinal));

        Assert.Equal(2, plan.Count);
        Assert.Equal("knowledge", plan[0].OperationType);
        Assert.Equal("mcp", plan[1].OperationType);
    }

    [Fact]
    public void Parse_accepts_a_clarification_only_plan()
    {
        var plan = AgentPlanParser.Parse(
            """{"steps":[{"operationType":"clarification","description":"Clarify request","question":"Which repository should I inspect?"}]}""",
            3,
            1,
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));

        var clarification = Assert.Single(plan);
        Assert.Equal("clarification", clarification.OperationType);
        Assert.Equal("Which repository should I inspect?", clarification.Question);
    }

    [Fact]
    public void Parse_rejects_clarification_plans_that_include_an_executable_step()
    {
        var exception = Assert.Throws<InvalidDataException>(() =>
            AgentPlanParser.Parse(
                """
                {"steps":[
                  {"operationType":"clarification","description":"Clarify request","question":"Which repository?"},
                  {"operationType":"knowledge","description":"Find repository","query":"Find the repository"}
                ]}
                """,
                3,
                1,
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal)));

        Assert.Contains("clarification", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_rejects_tools_outside_the_profile_allowlist()
    {
        var exception = Assert.Throws<InvalidDataException>(() =>
            AgentPlanParser.Parse(
                """{"steps":[{"operationType":"mcp","description":"Read data","toolName":"not.allowed","arguments":{}}]}""",
                3,
                1,
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal)));

        Assert.Contains("unauthorized", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_rejects_plans_that_exceed_step_or_tool_call_limits()
    {
        var exception = Assert.Throws<InvalidDataException>(() =>
            AgentPlanParser.Parse(
                """
                {"steps":[
                  {"operationType":"mcp","description":"Read one","toolName":"workspace.summary","arguments":{}},
                  {"operationType":"mcp","description":"Read two","toolName":"workspace.summary","arguments":{}}
                ]}
                """,
                2,
                1,
                new HashSet<string>(["workspace.summary"], StringComparer.Ordinal),
                new HashSet<string>(["workspace.summary"], StringComparer.Ordinal)));

        Assert.Contains("tool-call limit", exception.Message, StringComparison.Ordinal);
    }
}
