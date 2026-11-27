using System.ComponentModel;
using ModelContextProtocol.Server;

namespace ToolMesh.DevMcpServer;

/// <summary>
/// Team task tools exposed over MCP. Read tools are side-effect free; write tools
/// change durable state so ToolMesh's approval workflow has something real to guard.
/// </summary>
[McpServerToolType]
public sealed class TaskTools(TaskStore store)
{
    private static readonly string[] Priorities = ["low", "medium", "high", "critical"];

    [McpServerTool(Name = "list_tasks", Title = "List team tasks", ReadOnly = true, OpenWorld = false)]
    [Description("Lists team tasks, optionally filtered by status ('open' or 'done'). Returns id, title, assignee, priority and status.")]
    public IReadOnlyList<TeamTask> ListTasks(
        [Description("Optional status filter: 'open' or 'done'.")] string? status = null) =>
        store.List(status);

    [McpServerTool(Name = "search_tasks", Title = "Search team tasks", ReadOnly = true, OpenWorld = false)]
    [Description("Finds tasks whose title, assignee or priority contains every word of the query.")]
    public IReadOnlyList<TeamTask> SearchTasks(
        [Description("Words to search for, e.g. 'critical login'.")] string query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 200)
        {
            throw new ArgumentException("Query must be 1 to 200 characters.");
        }

        return store.Search(query);
    }

    [McpServerTool(Name = "create_task", Title = "Create a team task", Destructive = false, OpenWorld = false)]
    [Description("Creates a new open task and returns it.")]
    public TeamTask CreateTask(
        [Description("Short task title.")] string title,
        [Description("Username of the assignee.")] string assignee,
        [Description("One of: low, medium, high, critical.")] string priority = "medium")
    {
        if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
        {
            throw new ArgumentException("Title must be 1 to 200 characters.");
        }

        if (string.IsNullOrWhiteSpace(assignee) || assignee.Length > 60)
        {
            throw new ArgumentException("Assignee must be 1 to 60 characters.");
        }

        var normalizedPriority = priority.Trim().ToLowerInvariant();
        if (!Priorities.Contains(normalizedPriority))
        {
            throw new ArgumentException("Priority must be low, medium, high or critical.");
        }

        return store.Create(title.Trim(), assignee.Trim(), normalizedPriority);
    }

    [McpServerTool(Name = "complete_task", Title = "Complete a team task", Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Marks a task as done. Completing an already-done task has no further effect.")]
    public TeamTask CompleteTask([Description("Task id, e.g. TASK-101.")] string id) =>
        store.Complete(id) ?? throw new ArgumentException($"Task '{id}' was not found.");

    [McpServerTool(Name = "delete_task", Title = "Delete a team task", Destructive = true, OpenWorld = false)]
    [Description("Permanently deletes a task.")]
    public string DeleteTask([Description("Task id, e.g. TASK-101.")] string id) =>
        store.Delete(id) ? $"Deleted {id}." : throw new ArgumentException($"Task '{id}' was not found.");
}
