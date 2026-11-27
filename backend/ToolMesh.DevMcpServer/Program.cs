using ToolMesh.DevMcpServer;

// A real MCP server for local development: register https://localhost:7300/mcp in
// the ToolMesh MCP gateway to exercise discovery, the Tool Explorer, agent tool
// steps and the approval workflow without any third-party account.
var builder = WebApplication.CreateBuilder(args);

// Bind to loopback only; this server has no authentication.
builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "https://localhost:7300");

builder.Services.AddSingleton<TaskStore>();
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new() { Name = "toolmesh-dev-tasks", Version = "1.0.0" };
    })
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<TaskTools>();

var app = builder.Build();

app.MapGet("/", () => Results.Text(
    "ToolMesh dev MCP server. Register https://localhost:7300/mcp in the ToolMesh MCP gateway."));
app.MapMcp("/mcp");

app.Run();
