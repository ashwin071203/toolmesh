using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Server;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using ToolMesh.API.Authentication;
using ToolMesh.API.Configuration;
using ToolMesh.API.Health;
using ToolMesh.API.Middleware;
using ToolMesh.API.Services;
using ToolMesh.Application;
using ToolMesh.Infrastructure;
using ToolMesh.Infrastructure.Background;
using ToolMesh.Infrastructure.Persistence;
using ToolMesh.Infrastructure.Telemetry;
using ToolMesh.Application.Interfaces;

var builder = WebApplication.CreateBuilder(args);
if (string.Equals(
        Environment.GetEnvironmentVariable("HOSTING_PROVIDER"),
        "render",
        StringComparison.OrdinalIgnoreCase))
{
    var portValue = Environment.GetEnvironmentVariable("PORT");
    if (!int.TryParse(portValue, out var port) || port is < 1 or > 65535)
    {
        throw new InvalidOperationException("Render must provide a valid PORT environment variable.");
    }

    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

ProductionConfigurationValidator.Validate(
    builder.Environment.IsProduction(),
    builder.Configuration);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    var knownNetwork = builder.Configuration["ForwardedHeaders:KnownNetwork"];
    if (!string.IsNullOrWhiteSpace(knownNetwork))
    {
        if (!System.Net.IPNetwork.TryParse(knownNetwork, out var network))
        {
            throw new InvalidOperationException(
                "ForwardedHeaders:KnownNetwork must be a valid CIDR network.");
        }

        options.KnownIPNetworks.Add(network);
    }
});
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many attempts. Please wait a minute and try again.",
            },
            options: (System.Text.Json.JsonSerializerOptions?)null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    };
    // Session upkeep (token refresh, profile, logout) runs on every page load,
    // so it gets a generous budget separate from credential attempts.
    options.AddPolicy("auth-session", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 12,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
});
builder.Services.AddSignalR();
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHostedService<McpServerLifecycleHostedService>();
// Single-service deployments (the free Render demo) have no separate worker process, so the
// API can host the knowledge ingestion, source sync and recovery loop itself.
if (builder.Configuration.GetValue<bool>("Workers:RunInApi"))
{
    builder.Services.AddHostedService<BackgroundJobWorker>();
}

builder.Services.AddMcpServer()
    .WithHttpTransport(options => { options.Stateless = true; })
    .WithListToolsHandler(McpGatewayProtocolHandlers.ListToolsAsync)
    .WithCallToolHandler(McpGatewayProtocolHandlers.CallToolAsync);
builder.Services.AddValidatorsFromAssemblyContaining<RegisterUserRequest>();
// Run the request validators before controller actions; invalid bodies get a
// 400 ValidationProblemDetails instead of reaching the application layer.
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IAgentExecutionEventPublisher, SignalRAgentExecutionEventPublisher>();
builder.Services.AddScoped<IWorkspaceNotificationPublisher, SignalRWorkspaceNotificationPublisher>();
builder.Services.AddSingleton<IUserIdProvider, SubjectClaimUserIdProvider>();
builder.Services.AddToolMeshTelemetry(builder.Configuration, "toolmesh-api");
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation())
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation());
builder.Services
    .AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"])
    .AddCheck<RedisHealthCheck>("redis", tags: ["ready"])
    .AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), tags: ["live"]);

var jwtKey = builder.Configuration["Jwt:Key"] ?? "development-toolmesh-key-change-me";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "ToolMesh";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ToolMesh-Users";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(options =>
{
    // Keep JWT claim names as issued (e.g. "sub"); controllers and the SignalR
    // user-id provider read the registered claim names rather than WS-* URIs.
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
    };
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(accessToken) &&
                context.HttpContext.Request.Path.StartsWithSegments("/hubs/agent-executions"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        },
    };
}).AddScheme<AuthenticationSchemeOptions, McpClientAuthenticationHandler>(
    McpClientAuthenticationDefaults.Scheme,
    _ => { });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("RegisteredMcpClient", policy =>
    {
        policy.AddAuthenticationSchemes(McpClientAuthenticationDefaults.Scheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(McpClientAuthenticationDefaults.ScopeClaim, McpClientAuthenticationDefaults.WorkspaceReadScope);
        policy.RequireClaim(McpClientAuthenticationDefaults.ScopeClaim, McpClientAuthenticationDefaults.ToolInvokeScope);
    });
});

builder.Host.UseSerilog((context, services, configuration) =>
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console()
        // Local troubleshooting: a rolling file survives closing the API window.
        .WriteTo.Logger(file => file
            .Filter.ByExcluding(_ => !context.HostingEnvironment.IsDevelopment())
            // Hosting diagnostics log full URLs, including one-time OAuth codes in callback
            // query strings; Serilog request logging already records the path without them.
            .Filter.ByExcluding(Serilog.Filters.Matching.FromSource("Microsoft.AspNetCore.Hosting.Diagnostics"))
            .WriteTo.File(
                Path.Combine(context.HostingEnvironment.ContentRootPath, "logs", "api-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information)));

var app = builder.Build();

if (builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ToolMeshDbContext>();
    await dbContext.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseForwardedHeaders();
app.UseSerilogRequestLogging();
app.UseRouting();
app.UseRateLimiter();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsProduction())
{
    app.UseHsts();
}
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/mcp") && !context.Request.IsHttps)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsync("HTTPS is required for the MCP endpoint.");
        return;
    }

    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.MapMcp("/mcp").RequireAuthorization("RegisteredMcpClient");
app.MapControllers();
app.MapHub<AgentExecutionHub>("/hubs/agent-executions").RequireAuthorization();

app.Run();

public partial class Program { }
