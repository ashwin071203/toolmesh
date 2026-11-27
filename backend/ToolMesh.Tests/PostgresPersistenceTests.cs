using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Tests;

/// <summary>
/// Runs only when a PostgreSQL server is reachable (the local Docker one by default, or
/// TOOLMESH_TEST_POSTGRES). Fake repositories cannot catch EF change-tracking bugs, so
/// these tests use the real infrastructure wiring against a throwaway database.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!PostgresTestDatabase.IsAvailable())
        {
            Skip = "PostgreSQL is not reachable; start it with `docker compose up -d postgres`.";
        }
    }
}

public sealed class PostgresTestDatabase : IAsyncLifetime
{
    private static readonly string AdminConnectionString =
        Environment.GetEnvironmentVariable("TOOLMESH_TEST_POSTGRES")
        ?? "Host=localhost;Port=5432;Database=toolmesh;Username=toolmesh;Password=toolmesh-local;Timeout=3";

    private static bool? _available;
    private readonly string _databaseName = $"toolmesh_test_{Guid.NewGuid():N}";

    public ServiceProvider Services { get; private set; } = null!;

    public static bool IsAvailable()
    {
        if (_available is not null) return _available.Value;
        try
        {
            using var connection = new NpgsqlConnection(AdminConnectionString);
            connection.Open();
            _available = true;
        }
        catch
        {
            _available = false;
        }

        return _available.Value;
    }

    public async Task InitializeAsync()
    {
        if (!IsAvailable()) return;
        await using (var admin = new NpgsqlConnection(AdminConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        var builder = new NpgsqlConnectionStringBuilder(AdminConnectionString) { Database = _databaseName };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = builder.ConnectionString,
                ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
                ["Jwt:Key"] = "postgres-persistence-tests-signing-key-0123456789",
                ["Jwt:Issuer"] = "ToolMesh",
                ["Jwt:Audience"] = "ToolMesh-Users",
                ["IntegrationCredentials:EncryptionKey"] = Convert.ToBase64String(new byte[32]),
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
        services.AddInfrastructure(configuration);
        Services = services.BuildServiceProvider();

        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ToolMeshDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (!IsAvailable()) return;
        await Services.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(AdminConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "ToolMesh.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}

public sealed class PostgresPersistenceTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    private async Task<(Guid UserId, Guid WorkspaceId)> CreateOwnerAndWorkspaceAsync(IServiceProvider services)
    {
        var auth = services.GetRequiredService<IAuthenticationService>();
        var user = await auth.RegisterAsync(
            new RegisterUserRequest("Test", "Owner", $"owner.{Guid.NewGuid():N}@example.com", "Test-Pass-123"),
            null,
            CancellationToken.None);
        var workspace = await services.GetRequiredService<IWorkspaceService>().CreateWorkspaceAsync(
            user.User.Id,
            new CreateWorkspaceRequest($"Test {Guid.NewGuid():N}", null),
            CancellationToken.None);
        return (user.User.Id, workspace.Id);
    }

    [PostgresFact]
    public async Task Different_teams_can_create_workspaces_with_the_same_name()
    {
        await using var scope = database.Services.CreateAsyncScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthenticationService>();
        var workspaces = scope.ServiceProvider.GetRequiredService<IWorkspaceService>();
        var name = $"Marketing {Guid.NewGuid():N}"[..20];
        var slugs = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var user = await auth.RegisterAsync(
                new RegisterUserRequest("Team", "Owner", $"team.{Guid.NewGuid():N}@example.com", "Test-Pass-123"),
                null,
                CancellationToken.None);
            var workspace = await workspaces.CreateWorkspaceAsync(
                user.User.Id,
                new CreateWorkspaceRequest(name, null),
                CancellationToken.None);
            Assert.Equal(name, workspace.Name);
            slugs.Add(workspace.Slug);
        }

        Assert.Equal(name.ToLowerInvariant().Replace(' ', '-'), slugs[0]);
        Assert.NotEqual(slugs[0], slugs[1]);
        Assert.StartsWith(slugs[0] + "-", slugs[1]);
    }

    [PostgresFact]
    public async Task Rotating_an_mcp_client_credential_persists_one_new_active_secret()
    {
        Guid userId, workspaceId;
        McpClientRegistrationResult client;
        await using (var scope = database.Services.CreateAsyncScope())
        {
            (userId, workspaceId) = await CreateOwnerAndWorkspaceAsync(scope.ServiceProvider);
            client = await scope.ServiceProvider.GetRequiredService<McpGatewayService>().RegisterClientAsync(
                userId,
                workspaceId,
                new RegisterMcpClientRequest($"client-{Guid.NewGuid():N}", null, null),
                CancellationToken.None);
        }

        McpClientCredentialResult rotated;
        await using (var scope = database.Services.CreateAsyncScope())
        {
            rotated = await scope.ServiceProvider.GetRequiredService<McpGatewayService>().RotateClientCredentialAsync(
                userId,
                workspaceId,
                client.ClientId,
                CancellationToken.None);
        }

        await using (var scope = database.Services.CreateAsyncScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<ToolMeshDbContext>().McpClients
                .Include(item => item.Credentials)
                .SingleAsync(item => item.ClientId == client.ClientId);
            var active = Assert.Single(stored.Credentials, credential => credential.RevokedAt is null);
            Assert.Equal(2, stored.Credentials.Count);
            Assert.True(BCrypt.Net.BCrypt.Verify(rotated.Secret, active.SecretHash));
            Assert.False(BCrypt.Net.BCrypt.Verify(client.Secret, active.SecretHash));
        }
    }

    [PostgresFact]
    public async Task Approval_decisions_are_persisted_with_the_request_status()
    {
        Guid userId, workspaceId, requestId;
        await using (var scope = database.Services.CreateAsyncScope())
        {
            (userId, workspaceId) = await CreateOwnerAndWorkspaceAsync(scope.ServiceProvider);
            var repository = scope.ServiceProvider.GetRequiredService<IApprovalRepository>();
            var policy = new ApprovalPolicy
            {
                WorkspaceId = workspaceId,
                CreatedByUserId = userId,
                Name = "Writes",
                Provider = "Tasks",
                Operation = "create_task",
                MinimumRiskLevel = "High",
            };
            await repository.AddPolicyAsync(policy, CancellationToken.None);
            var request = new ApprovalRequest
            {
                WorkspaceId = workspaceId,
                PolicyId = policy.Id,
                PolicyVersion = 1,
                RequestedByUserId = userId,
                Provider = "Tasks",
                Operation = "create_task",
                ToolIdentifier = "create_task",
                TargetResource = "tasks",
                RiskLevel = "High",
                ArgumentsEncrypted = "x",
                ArgumentsRedacted = "{}",
                ExpectedEffect = "Creates a task",
                Reason = "Test",
                OperationHash = new string('a', 64),
                ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
            };
            await repository.AddRequestAsync(request, CancellationToken.None);
            requestId = request.Id;
        }

        await using (var scope = database.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IApprovalRepository>();
            var request = await repository.GetRequestAsync(workspaceId, requestId, CancellationToken.None);
            await repository.AddDecisionAsync(
                request!,
                new ApprovalDecision
                {
                    ApprovalRequestId = requestId,
                    DecidedByUserId = userId,
                    Decision = "Approved",
                    Comment = "ok",
                    DecidedAtUtc = DateTime.UtcNow,
                    OperationHashVerified = new string('a', 64),
                },
                CancellationToken.None);
        }

        await using (var scope = database.Services.CreateAsyncScope())
        {
            var request = await scope.ServiceProvider.GetRequiredService<IApprovalRepository>()
                .GetRequestAsync(workspaceId, requestId, CancellationToken.None);
            Assert.Equal("Approved", request!.Status);
            Assert.Equal("Approved", Assert.Single(request.Decisions).Decision);
        }
    }
}
