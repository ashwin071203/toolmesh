using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using DomainMcpClient = ToolMesh.Domain.McpClient;
using SdkMcpClient = ModelContextProtocol.Client.McpClient;

namespace ToolMesh.Tests;

public sealed class McpClientEndpointAuthenticationTests
{
    private const string ClientId = "registered-mcp-client";
    private const string ClientSecret = "registered-client-secret";
    private const string JwtKey = "development-toolmesh-key-change-me";
    private static readonly Guid WorkspaceId = Guid.Parse("1c3fb6b5-1f91-4bd0-8acd-91862c7988b9");

    [Fact]
    public async Task Registered_client_can_list_and_call_the_read_only_workspace_summary_over_mcp()
    {
        var client = CreateRegisteredClient();
        var gatewayRepository = new McpGatewayRepositoryStub(client);
        using var factory = CreateFactory(client, gatewayRepository: gatewayRepository);
        using var httpClient = CreateHttpsClient(factory);
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri("https://localhost/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["Authorization"] = CreateBasicAuthorization(ClientId, ClientSecret),
                },
            },
            httpClient,
            NullLoggerFactory.Instance);

        await using var mcpClient = await SdkMcpClient.CreateAsync(transport);
        var tools = await mcpClient.ListToolsAsync();
        var tool = Assert.Single(tools);
        Assert.Contains("read-only", tool.Description, StringComparison.OrdinalIgnoreCase);

        var result = await mcpClient.CallToolAsync(
            tool.Name,
            new Dictionary<string, object?>
            {
                ["workspaceId"] = WorkspaceId.ToString(),
            });

        Assert.Null(result.IsError);
        var text = Assert.Single(result.Content.OfType<TextContentBlock>());
        using var document = System.Text.Json.JsonDocument.Parse(text.Text);
        Assert.Equal(WorkspaceId, document.RootElement.GetProperty("workspaceId").GetGuid());
        Assert.Equal("Operations", document.RootElement.GetProperty("name").GetString());
        Assert.Equal("read-only", document.RootElement.GetProperty("risk").GetString());
        var successfulInvocation = Assert.Single(gatewayRepository.RecordedInvocations);
        Assert.Equal("workspace.summary", successfulInvocation.ToolName);
        Assert.True(successfulInvocation.Succeeded);

        var crossWorkspaceResult = await mcpClient.CallToolAsync(
            tool.Name,
            new Dictionary<string, object?>
            {
                ["workspaceId"] = Guid.NewGuid().ToString(),
            });
        Assert.True(crossWorkspaceResult.IsError);
        Assert.Equal(2, gatewayRepository.RecordedInvocations.Count);
        Assert.False(gatewayRepository.RecordedInvocations[1].Succeeded);
    }

    [Fact]
    public async Task User_triggered_mcp_invocation_records_authenticated_actor_in_audit()
    {
        var userId = Guid.NewGuid();
        var client = CreateRegisteredClient();
        var auditRepository = new AuditRepositoryStub();
        using var factory = CreateFactory(
            client,
            WorkspaceRole.Owner,
            auditRepository: auditRepository);
        using var httpClient = CreateHttpsClient(factory);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/mcp/workspaces/{WorkspaceId}/clients/{ClientId}/tools/workspace.summary/invoke")
        {
            Content = JsonContent.Create(new InvokeMcpToolRequest(
                ClientSecret,
                new Dictionary<string, object?> { ["workspaceId"] = WorkspaceId.ToString() })),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateUserJwt(userId));

        using var response = await httpClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auditEvent = Assert.Single(auditRepository.Events);
        Assert.Equal(userId, auditEvent.ActorUserId);
        Assert.Equal("McpToolInvocation", auditEvent.EventType);
    }

    [Theory]
    [InlineData("expired", HttpStatusCode.Unauthorized)]
    [InlineData("revoked", HttpStatusCode.Unauthorized)]
    [InlineData("wrong-secret", HttpStatusCode.Unauthorized)]
    [InlineData("insufficient-scope", HttpStatusCode.Forbidden)]
    public async Task Invalid_client_credentials_and_scopes_cannot_access_the_mcp_endpoint(
        string scenario,
        HttpStatusCode expectedStatus)
    {
        var client = CreateRegisteredClient();
        var suppliedSecret = ClientSecret;
        if (scenario == "expired")
        {
            client.Credentials.Single().ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        }
        else if (scenario == "revoked")
        {
            client.Status = McpClientStatus.Revoked;
            client.RevokedAt = DateTime.UtcNow;
        }
        else if (scenario == "wrong-secret")
        {
            suppliedSecret = "not-the-registered-secret";
        }
        else if (scenario == "insufficient-scope")
        {
            client.AllowedScopes = "workspace:read";
        }

        using var factory = CreateFactory(client);
        using var httpClient = CreateHttpsClient(factory);
        using var request = CreateMcpInitializeRequest();
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(
            CreateBasicAuthorization(ClientId, suppliedSecret));

        using var response = await httpClient.SendAsync(request);

        Assert.Equal(expectedStatus, response.StatusCode);
    }

    [Fact]
    public async Task Ordinary_user_jwt_does_not_authorize_the_mcp_endpoint()
    {
        using var factory = CreateFactory(CreateRegisteredClient());
        using var httpClient = CreateHttpsClient(factory);
        using var request = CreateMcpInitializeRequest();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateUserJwt());

        using var response = await httpClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Workspace_admin_can_rotate_and_revoke_mcp_client_credentials()
    {
        var client = CreateRegisteredClient();
        var originalCredential = client.Credentials.Single();
        using var factory = CreateFactory(client, WorkspaceRole.Owner);
        using var httpClient = CreateHttpsClient(factory);

        using var rotateRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/mcp/workspaces/{WorkspaceId}/clients/{ClientId}/credentials/rotate");
        rotateRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateUserJwt());
        using var rotateResponse = await httpClient.SendAsync(rotateRequest);

        Assert.True(
            rotateResponse.StatusCode == HttpStatusCode.OK,
            $"Expected credential rotation to succeed, received {(int)rotateResponse.StatusCode}: {await rotateResponse.Content.ReadAsStringAsync()}");
        var rotated = await rotateResponse.Content.ReadFromJsonAsync<McpClientCredentialResult>();
        Assert.NotNull(rotated);
        Assert.Equal(ClientId, rotated.ClientId);
        Assert.NotEqual(ClientSecret, rotated.Secret);
        Assert.NotNull(originalCredential.RevokedAt);
        Assert.Contains(client.Credentials, credential => credential.RevokedAt is null);

        using var oldCredentialRequest = CreateMcpInitializeRequest();
        oldCredentialRequest.Headers.Authorization = AuthenticationHeaderValue.Parse(
            CreateBasicAuthorization(ClientId, ClientSecret));
        using var oldCredentialResponse = await httpClient.SendAsync(oldCredentialRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, oldCredentialResponse.StatusCode);

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri("https://localhost/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["Authorization"] = CreateBasicAuthorization(ClientId, rotated.Secret),
                },
            },
            httpClient,
            NullLoggerFactory.Instance);
        await using (var mcpClient = await SdkMcpClient.CreateAsync(transport))
        {
            Assert.Single(await mcpClient.ListToolsAsync());
        }

        using var revokeRequest = new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/v1/mcp/workspaces/{WorkspaceId}/clients/{ClientId}");
        revokeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateUserJwt());
        using var revokeResponse = await httpClient.SendAsync(revokeRequest);
        Assert.Equal(HttpStatusCode.NoContent, revokeResponse.StatusCode);

        using var revokedCredentialRequest = CreateMcpInitializeRequest();
        revokedCredentialRequest.Headers.Authorization = AuthenticationHeaderValue.Parse(
            CreateBasicAuthorization(ClientId, rotated.Secret));
        using var revokedCredentialResponse = await httpClient.SendAsync(revokedCredentialRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, revokedCredentialResponse.StatusCode);
    }

    [Fact]
    public async Task Workspace_member_cannot_rotate_mcp_client_credentials()
    {
        var client = CreateRegisteredClient();
        using var factory = CreateFactory(client, WorkspaceRole.Member);
        using var httpClient = CreateHttpsClient(factory);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/mcp/workspaces/{WorkspaceId}/clients/{ClientId}/credentials/rotate");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateUserJwt());

        using var response = await httpClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(client.Credentials.Single().RevokedAt);
    }

    [Fact]
    public async Task Workspace_admin_can_list_discovery_history()
    {
        var client = CreateRegisteredClient();
        var gatewayRepository = new McpGatewayRepositoryStub(client);
        using var factory = CreateFactory(client, WorkspaceRole.Owner, gatewayRepository);
        using var httpClient = CreateHttpsClient(factory);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/mcp/workspaces/{WorkspaceId}/discovery-runs");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateUserJwt());

        using var response = await httpClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var runs = await response.Content.ReadFromJsonAsync<List<McpDiscoveryRunDto>>();
        var run = Assert.Single(runs!);
        Assert.Equal(gatewayRepository.DiscoveryRunId, run.Id);
        Assert.True(run.Succeeded);
        Assert.Equal(2, run.DiscoveredToolCount);
    }

    [Fact]
    public async Task Http_transport_is_rejected_before_mcp_client_authentication()
    {
        using var factory = CreateFactory(CreateRegisteredClient());
        using var httpClient = factory.CreateClient();
        using var request = CreateMcpInitializeRequest();

        using var response = await httpClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        });

    private static WebApplicationFactory<Program> CreateFactory(
        DomainMcpClient client,
        WorkspaceRole? membershipRole = null,
        McpGatewayRepositoryStub? gatewayRepository = null,
        AuditRepositoryStub? auditRepository = null)
    {
        gatewayRepository ??= new McpGatewayRepositoryStub(client);
        auditRepository ??= new AuditRepositoryStub();
        var workspaceRepository = new WorkspaceRepositoryStub(new Workspace
        {
            Id = WorkspaceId,
            OwnerId = Guid.NewGuid(),
            Name = "Operations",
        }, membershipRole);

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseContentRoot(AppContext.BaseDirectory);
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = "Host=localhost;Database=toolmesh_test;Username=test;Password=test",
                    ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
                    ["Jwt:Key"] = JwtKey,
                    ["Jwt:Issuer"] = "ToolMesh",
                    ["Jwt:Audience"] = "ToolMesh-Users",
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpGatewayRepository>();
                services.AddSingleton<IMcpGatewayRepository>(gatewayRepository);
                services.RemoveAll<IWorkspaceRepository>();
                services.AddSingleton<IWorkspaceRepository>(workspaceRepository);
                services.RemoveAll<IAuditRepository>();
                services.AddSingleton<IAuditRepository>(auditRepository);
            });
        });
    }

    private static DomainMcpClient CreateRegisteredClient()
    {
        var client = new DomainMcpClient
        {
            WorkspaceId = WorkspaceId,
            CreatedByUserId = Guid.NewGuid(),
            Name = "Test MCP client",
            ClientId = ClientId,
            AllowedScopes = "workspace:read,tool:invoke",
            Status = McpClientStatus.Active,
        };
        client.Credentials.Add(new McpClientCredential
        {
            ClientId = client.Id,
            SecretHash = BCrypt.Net.BCrypt.HashPassword(ClientSecret),
            Scheme = "mcp-client-secret",
            ExpiresAt = DateTime.UtcNow.AddHours(1),
        });
        return client;
    }

    private static HttpRequestMessage CreateMcpInitializeRequest()
    {
        return new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
    }

    private static string CreateBasicAuthorization(string clientId, string secret)
    {
        return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{secret}"));
    }

    private static string CreateUserJwt(Guid? userId = null)
    {
        var token = new JwtSecurityToken(
            issuer: "ToolMesh",
            audience: "ToolMesh-Users",
            claims: [new Claim("sub", (userId ?? Guid.NewGuid()).ToString())],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class McpGatewayRepositoryStub : IMcpGatewayRepository
    {
        private readonly DomainMcpClient _client;
        private readonly McpTool _workspaceSummaryTool = new()
        {
            WorkspaceId = WorkspaceId,
            ServerId = Guid.NewGuid(),
            ToolName = "workspace.summary",
            Description = "Returns a read-only summary for the authorized workspace.",
            InputSchema = "{\"type\":\"object\",\"required\":[\"workspaceId\"],\"properties\":{\"workspaceId\":{\"type\":\"string\"}}}",
            RequiredPermissions = "workspace:read",
            RiskLevel = McpToolRiskLevel.ReadOnly,
            Enabled = true,
            HandlerReference = "ToolMeshMcpTools.GetWorkspaceSummary",
        };
        private readonly List<McpInvocation> _recordedInvocations = [];
        private readonly McpDiscoveryRun _discoveryRun = new()
        {
            WorkspaceId = WorkspaceId,
            ServerId = Guid.NewGuid(),
            Succeeded = true,
            DiscoveredToolCount = 2,
        };

        public IReadOnlyList<McpInvocation> RecordedInvocations => _recordedInvocations;
        public Guid DiscoveryRunId => _discoveryRun.Id;

        public McpGatewayRepositoryStub(DomainMcpClient client)
        {
            _client = client;
        }

        public Task<DomainMcpClient?> GetClientByClientIdAsync(string clientId, CancellationToken cancellationToken) =>
            Task.FromResult<DomainMcpClient?>(clientId == _client.ClientId ? _client : null);

        public Task<DomainMcpClient?> GetClientByClientIdAsync(Guid workspaceId, string clientId, CancellationToken cancellationToken) =>
            Task.FromResult<DomainMcpClient?>(
                workspaceId == _client.WorkspaceId && clientId == _client.ClientId ? _client : null);

        public Task<IReadOnlyList<McpClientCredential>> GetClientCredentialsAsync(Guid clientId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<McpClientCredential>>(_client.Credentials.ToList());

        public Task<DomainMcpClient?> GetClientByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<DomainMcpClient?>(id == _client.Id ? _client : null);

        public Task<IReadOnlyList<DomainMcpClient>> ListClientsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddClientAsync(DomainMcpClient client, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateClientAsync(DomainMcpClient client, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task AddClientCredentialAsync(McpClientCredential credential, CancellationToken cancellationToken)
        {
            // Mirrors EF relationship fix-up: a saved credential appears on its client.
            if (credential.ClientId == _client.Id)
            {
                _client.Credentials.Add(credential);
            }

            return Task.CompletedTask;
        }

        public Task<McpServer?> GetServerByIdAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<McpServer?> GetServerByNameAsync(Guid workspaceId, string name, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<McpServer>> ListServersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<McpServer>> ListEnabledServersAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<McpServer>>([]);

        public Task AddServerAsync(McpServer server, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateServerAsync(McpServer server, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<McpTool?> GetToolByNameAsync(Guid workspaceId, string toolName, CancellationToken cancellationToken) =>
            Task.FromResult<McpTool?>(
                workspaceId == WorkspaceId && toolName == _workspaceSummaryTool.ToolName
                    ? _workspaceSummaryTool
                    : null);

        public Task<IReadOnlyList<McpTool>> ListToolsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<McpTool>>(
                workspaceId == WorkspaceId ? [_workspaceSummaryTool] : []);

        public Task<IReadOnlyList<McpInvocation>> ListInvocationsAsync(
            Guid workspaceId,
            int skip,
            int take,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<McpDiscoveryRun>> ListDiscoveryRunsAsync(
            Guid workspaceId,
            int skip,
            int take,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<McpDiscoveryRun>>(
                workspaceId == WorkspaceId ? [_discoveryRun] : []);

        public Task AddInvocationAsync(McpInvocation invocation, CancellationToken cancellationToken)
        {
            _recordedInvocations.Add(invocation);
            return Task.CompletedTask;
        }

        public Task AddDiscoveryRunAsync(McpDiscoveryRun run, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task AddToolAsync(McpTool tool, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateToolAsync(McpTool tool, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class AuditRepositoryStub : IAuditRepository
    {
        public List<AuditEvent> Events { get; } = [];

        public Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<long> CountAsync(AuditEventFilter filter, CancellationToken cancellationToken) =>
            Task.FromResult(0L);

        public Task<IReadOnlyList<AuditEvent>> ListAsync(
            AuditEventFilter filter,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>([]);
    }

    private sealed class WorkspaceRepositoryStub : IWorkspaceRepository
    {
        private readonly Workspace _workspace;
        private readonly WorkspaceRole? _membershipRole;

        public WorkspaceRepositoryStub(Workspace workspace, WorkspaceRole? membershipRole)
        {
            _workspace = workspace;
            _membershipRole = membershipRole;
        }

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<Workspace?>(id == _workspace.Id ? _workspace : null);

        public Task<WorkspaceMember?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<WorkspaceMember?>(
                workspaceId == _workspace.Id && _membershipRole.HasValue
                    ? new WorkspaceMember
                    {
                        WorkspaceId = workspaceId,
                        UserId = userId,
                        Role = _membershipRole.Value,
                    }
                    : null);

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceMember>> GetMembersAsync(Guid workspaceId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Workspace workspace, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task RemoveMemberAsync(WorkspaceMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetInvitationByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<WorkspaceInvitation?> GetPendingInvitationAsync(Guid workspaceId, string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceInvitation>> GetPendingInvitationsForEmailAsync(string email, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateInvitationAsync(WorkspaceInvitation invitation, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
