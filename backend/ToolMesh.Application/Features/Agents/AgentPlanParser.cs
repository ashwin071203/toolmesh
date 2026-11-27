using System.Text.Json;

namespace ToolMesh.Application;

public sealed record AgentPlanStep(
    string OperationType,
    string Description,
    string? Query,
    string? ToolName,
    Dictionary<string, object?>? Arguments,
    string? Question = null);

public static class AgentPlanParser
{
    private const int MaximumDescriptionLength = 500;
    private const int MaximumQueryLength = 200;

    public static IReadOnlyList<AgentPlanStep> Parse(
        string modelOutput,
        int maximumSteps,
        int maximumToolCalls,
        IReadOnlySet<string> allowedToolNames,
        IReadOnlySet<string> availableToolNames)
    {
        if (maximumSteps is < 1 or > 20 || maximumToolCalls is < 0 or > 20)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumSteps));
        }

        var jsonStart = modelOutput.IndexOf('{');
        var jsonEnd = modelOutput.LastIndexOf('}');
        if (jsonStart < 0 || jsonEnd <= jsonStart)
        {
            throw new InvalidDataException("The agent planner did not return a JSON plan.");
        }

        AgentPlanDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<AgentPlanDocument>(
                modelOutput[jsonStart..(jsonEnd + 1)],
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The agent planner returned an invalid JSON plan.", exception);
        }

        var steps = document?.Steps;
        if (steps is null || steps.Count is < 1 || steps.Count > maximumSteps)
        {
            throw new InvalidDataException("The agent planner returned an empty or oversized plan.");
        }

        var toolCalls = 0;
        foreach (var step in steps)
        {
            if (string.IsNullOrWhiteSpace(step.Description) ||
                step.Description.Trim().Length > MaximumDescriptionLength)
            {
                throw new InvalidDataException("The agent planner returned an invalid step description.");
            }

            if (string.Equals(step.OperationType, "clarification", StringComparison.OrdinalIgnoreCase))
            {
                if (steps.Count != 1 ||
                    string.IsNullOrWhiteSpace(step.Question) ||
                    step.Question.Trim().Length > MaximumDescriptionLength ||
                    step.Query is not null ||
                    step.ToolName is not null ||
                    step.Arguments is not null)
                {
                    throw new InvalidDataException("The agent planner returned an invalid clarification step.");
                }

                continue;
            }

            if (string.Equals(step.OperationType, "knowledge", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(step.Query) ||
                    step.Query.Trim().Length is < 2 or > MaximumQueryLength ||
                    step.ToolName is not null ||
                    step.Arguments is not null ||
                    step.Question is not null)
                {
                    throw new InvalidDataException("The agent planner returned an invalid knowledge step.");
                }

                continue;
            }

            if (!string.Equals(step.OperationType, "mcp", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(step.ToolName) ||
                !allowedToolNames.Contains(step.ToolName) ||
                !availableToolNames.Contains(step.ToolName) ||
                step.Arguments is null ||
                step.Query is not null ||
                step.Question is not null)
            {
                throw new InvalidDataException("The agent planner returned an unauthorized MCP step.");
            }

            toolCalls++;
            if (toolCalls > maximumToolCalls)
            {
                throw new InvalidDataException("The agent planner exceeded the configured tool-call limit.");
            }
        }

        return steps
            .Select(step => step with
            {
                OperationType = step.OperationType.Trim().ToLowerInvariant(),
                Description = step.Description.Trim(),
                Query = step.Query?.Trim(),
                ToolName = step.ToolName?.Trim(),
                Question = step.Question?.Trim(),
            })
            .ToArray();
    }

    private sealed record AgentPlanDocument(IReadOnlyList<AgentPlanStep>? Steps);
}
