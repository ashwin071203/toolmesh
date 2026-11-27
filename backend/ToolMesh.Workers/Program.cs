using ToolMesh.Workers;
using ToolMesh.Infrastructure;
using ToolMesh.Infrastructure.Telemetry;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddToolMeshTelemetry(builder.Configuration, "toolmesh-worker");
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
