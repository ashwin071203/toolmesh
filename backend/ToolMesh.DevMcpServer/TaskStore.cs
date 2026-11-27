using System.Text.Json;

namespace ToolMesh.DevMcpServer;

public sealed record TeamTask(
    string Id,
    string Title,
    string Assignee,
    string Priority,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

/// <summary>
/// Durable JSON-file task store. Small and single-process by design: this server
/// exists so the ToolMesh MCP gateway can be exercised end to end on localhost.
/// </summary>
public sealed class TaskStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;
    private readonly Lock _gate = new();
    private List<TeamTask> _tasks;

    public TaskStore(IConfiguration configuration)
    {
        var configured = configuration["TaskStore:Path"];
        _path = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ToolMesh",
                "dev-mcp-tasks.json")
            : configured;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _tasks = File.Exists(_path)
            ? JsonSerializer.Deserialize<List<TeamTask>>(File.ReadAllText(_path), JsonOptions) ?? []
            : Seed();
        Save();
    }

    public IReadOnlyList<TeamTask> List(string? status)
    {
        lock (_gate)
        {
            return _tasks
                .Where(task => string.IsNullOrWhiteSpace(status) ||
                    string.Equals(task.Status, status, StringComparison.OrdinalIgnoreCase))
                .OrderBy(task => task.Status == "done")
                .ThenByDescending(task => PriorityRank(task.Priority))
                .ToList();
        }
    }

    public IReadOnlyList<TeamTask> Search(string query)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lock (_gate)
        {
            return _tasks
                .Where(task => terms.All(term =>
                    task.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    task.Assignee.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    task.Priority.Contains(term, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
    }

    public TeamTask Create(string title, string assignee, string priority)
    {
        lock (_gate)
        {
            var task = new TeamTask(
                $"TASK-{_tasks.Count + 101}",
                title,
                assignee,
                priority,
                "open",
                DateTime.UtcNow,
                null);
            _tasks.Add(task);
            Save();
            return task;
        }
    }

    public TeamTask? Complete(string id)
    {
        lock (_gate)
        {
            var index = _tasks.FindIndex(task => string.Equals(task.Id, id, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return null;
            if (_tasks[index].Status != "done")
            {
                _tasks[index] = _tasks[index] with { Status = "done", CompletedAtUtc = DateTime.UtcNow };
                Save();
            }

            return _tasks[index];
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            var removed = _tasks.RemoveAll(task => string.Equals(task.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) Save();
            return removed;
        }
    }

    private void Save()
    {
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_tasks, JsonOptions));
        File.Move(temp, _path, overwrite: true);
    }

    private static int PriorityRank(string priority) => priority.ToLowerInvariant() switch
    {
        "critical" => 3,
        "high" => 2,
        "medium" => 1,
        _ => 0,
    };

    private static List<TeamTask> Seed()
    {
        var now = DateTime.UtcNow;
        return
        [
            new("TASK-101", "Fix login timeout on mobile Safari", "priya", "critical", "open", now.AddDays(-3), null),
            new("TASK-102", "Rotate staging database credentials", "marco", "high", "open", now.AddDays(-2), null),
            new("TASK-103", "Write postmortem for Sev1 payment outage", "priya", "high", "open", now.AddDays(-1), null),
            new("TASK-104", "Upgrade Redis to 7.4 in production", "alex", "medium", "open", now.AddDays(-5), null),
            new("TASK-105", "Document release checklist", "sam", "low", "done", now.AddDays(-9), now.AddDays(-4)),
        ];
    }
}
