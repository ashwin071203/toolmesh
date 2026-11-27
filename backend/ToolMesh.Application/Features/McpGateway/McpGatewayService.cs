using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using ToolMesh.Application.Telemetry;

namespace ToolMesh.Application;

public sealed class McpGatewayService : IMcpGatewayService, IApprovedToolExecutor
{
    private const string WorkspaceReadScope = "workspace:read";
    private const string ToolInvokeScope = "tool:invoke";
    private readonly IMcpGatewayRepository _gatewayRepository;
    private readonly IApprovalRepository _approvalRepository;
    private readonly IUserRepository _userRepository;
    private readonly IWorkspaceRepository _workspaceRepository;
    private readonly IIntegrationCredentialProtector _credentialProtector;
    private readonly IMcpRemoteServerClient _remoteServerClient;
    private readonly IAuditRepository _auditRepository;

    public McpGatewayService(
        IMcpGatewayRepository gatewayRepository,
        IApprovalRepository approvalRepository,
        IUserRepository userRepository,
        IWorkspaceRepository workspaceRepository,
        IIntegrationCredentialProtector credentialProtector,
        IMcpRemoteServerClient remoteServerClient,
        IAuditRepository auditRepository)
    {
        _gatewayRepository = gatewayRepository;
        _approvalRepository = approvalRepository;
        _userRepository = userRepository;
        _workspaceRepository = workspaceRepository;
        _credentialProtector = credentialProtector;
        _remoteServerClient = remoteServerClient;
        _auditRepository = auditRepository;
    }

    public async Task<McpServerDto> RegisterServerAsync(Guid userId, Guid workspaceId, RegisterMcpServerRequest request, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        if (!IsAdministrator(membership.Role))
        {
            throw new UnauthorizedAccessException("Only workspace administrators can register MCP servers.");
        }

        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("An MCP server name is required.");
        }

        var transportType = NormalizeTransport(request.TransportType);
        var baseUrl = (request.BaseUrl ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(baseUrl) && transportType != "stdio")
        {
            throw new InvalidOperationException("A base URL is required for HTTP-based MCP servers.");
        }
        if (transportType != "stdio")
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var serverUri) ||
                serverUri.UserInfo.Length > 0 ||
                serverUri.Query.Length > 0 ||
                serverUri.Fragment.Length > 0 ||
                (serverUri.Scheme != Uri.UriSchemeHttps &&
                 !(serverUri.Scheme == Uri.UriSchemeHttp && serverUri.IsLoopback)))
            {
                throw new InvalidOperationException(
                    "MCP server URLs must use HTTPS, or loopback HTTP for local development, and cannot include credentials or query values.");
            }

            baseUrl = serverUri.ToString();
        }

        var authType = NormalizeAuthType(request.AuthType);
        var encryptedBearerToken = string.IsNullOrWhiteSpace(request.BearerToken)
            ? null
            : _credentialProtector.Protect(request.BearerToken.Trim());
        var server = await _gatewayRepository.GetServerByNameAsync(workspaceId, name, cancellationToken);
        if (server is null)
        {
            if (authType == "bearer" && encryptedBearerToken is null)
            {
                throw new InvalidOperationException("A bearer token is required for bearer-authenticated MCP servers.");
            }

            server = new McpServer
            {
                WorkspaceId = workspaceId,
                CreatedByUserId = userId,
                Name = name,
                BaseUrl = baseUrl,
                TransportType = transportType,
                AuthType = authType,
                AuthTokenEncrypted = encryptedBearerToken,
                Status = McpServerStatus.Connecting,
                IsEnabled = true,
                UpdatedAt = DateTime.UtcNow,
            };

            await _gatewayRepository.AddServerAsync(server, cancellationToken);
        }
        else
        {
            server.BaseUrl = baseUrl;
            server.TransportType = transportType;
            if (authType == "bearer" && encryptedBearerToken is null && server.AuthTokenEncrypted is null)
            {
                throw new InvalidOperationException("A bearer token is required for bearer-authenticated MCP servers.");
            }
            server.AuthType = authType;
            server.AuthTokenEncrypted = authType == "none"
                ? null
                : encryptedBearerToken ?? server.AuthTokenEncrypted;
            server.IsEnabled = true;
            server.Status = McpServerStatus.Connecting;
            server.UpdatedAt = DateTime.UtcNow;
            server.LastHeartbeatAt = null;
            await _gatewayRepository.UpdateServerAsync(server, cancellationToken);
        }

        var tool = await _gatewayRepository.GetToolByNameAsync(workspaceId, "workspace.summary", cancellationToken);
        if (tool is null)
        {
            tool = new McpTool
            {
                WorkspaceId = workspaceId,
                ServerId = server.Id,
                Provider = "ToolMesh",
                ToolName = "workspace.summary",
                Description = "Returns a read-only summary for the authorized workspace.",
                InputSchema = "{\"type\":\"object\",\"required\":[\"workspaceId\"],\"properties\":{\"workspaceId\":{\"type\":\"string\"}}}",
                OutputSchema = "{\"type\":\"object\",\"properties\":{\"status\":{\"type\":\"string\"},\"workspaceId\":{\"type\":\"string\"},\"risk\":{\"type\":\"string\"}}}",
                RequiredPermissions = "workspace:read",
                RiskLevel = McpToolRiskLevel.ReadOnly,
                Enabled = true,
                Version = "1.0.0",
                HandlerReference = "ToolMeshMcpTools.GetWorkspaceSummary",
                Server = server,
                Workspace = server.Workspace,
            };

            await _gatewayRepository.AddToolAsync(tool, cancellationToken);
        }

        await DiscoverServerCoreAsync(server, cancellationToken);
        return new McpServerDto(
            server.Id,
            server.WorkspaceId,
            server.Name,
            server.BaseUrl,
            server.TransportType,
            server.AuthType,
            server.IsEnabled,
            server.Status.ToString(),
            server.CreatedAt,
            server.UpdatedAt,
            server.LastHeartbeatAt,
            server.LastError);
    }

    public async Task<IReadOnlyList<McpServerDto>> ListServersAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        var servers = await _gatewayRepository.ListServersAsync(workspaceId, cancellationToken);
        return servers.Select(server => new McpServerDto(
            server.Id,
            server.WorkspaceId,
            server.Name,
            server.BaseUrl,
            server.TransportType,
            server.AuthType,
            server.IsEnabled,
            server.Status.ToString(),
            server.CreatedAt,
            server.UpdatedAt,
            server.LastHeartbeatAt,
            server.LastError)).ToList();
    }

    public async Task<McpServerDto> DiscoverServerAsync(
        Guid userId,
        Guid workspaceId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var server = await _gatewayRepository.GetServerByIdAsync(serverId, cancellationToken)
            ?? throw new KeyNotFoundException("The MCP server was not found.");
        if (server.WorkspaceId != workspaceId)
        {
            throw new KeyNotFoundException("The MCP server was not found for this workspace.");
        }
        if (!server.IsEnabled)
        {
            throw new InvalidOperationException("The MCP server is disabled.");
        }

        await DiscoverServerCoreAsync(server, cancellationToken);
        return ToServerDto(server);
    }

    public async Task<McpServerDto> DisconnectServerAsync(
        Guid userId,
        Guid workspaceId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var server = await _gatewayRepository.GetServerByIdAsync(serverId, cancellationToken)
            ?? throw new KeyNotFoundException("The MCP server was not found.");
        if (server.WorkspaceId != workspaceId)
        {
            throw new KeyNotFoundException("The MCP server was not found for this workspace.");
        }

        server.IsEnabled = false;
        server.Status = McpServerStatus.Offline;
        server.UpdatedAt = DateTime.UtcNow;
        foreach (var tool in server.Tools)
        {
            tool.Enabled = false;
        }
        await _gatewayRepository.UpdateServerAsync(server, cancellationToken);
        return ToServerDto(server);
    }

    public async Task CheckEnabledServersAsync(CancellationToken cancellationToken)
    {
        var servers = await _gatewayRepository.ListEnabledServersAsync(cancellationToken);
        foreach (var server in servers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await DiscoverServerCoreAsync(server, cancellationToken);
        }
    }

    public async Task<McpToolDto> UpdateToolPolicyAsync(
        Guid userId,
        Guid workspaceId,
        Guid toolId,
        UpdateMcpToolPolicyRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var tool = (await _gatewayRepository.ListToolsAsync(workspaceId, cancellationToken))
            .FirstOrDefault(candidate => candidate.Id == toolId)
            ?? throw new KeyNotFoundException("The MCP tool was not found for this workspace.");
        if (!Enum.TryParse<McpToolRiskLevel>(request.RiskLevel, ignoreCase: true, out var riskLevel) ||
            !Enum.IsDefined(riskLevel))
        {
            throw new InvalidOperationException("The requested MCP tool risk level is invalid.");
        }
        if (request.Enabled)
        {
            var server = await _gatewayRepository.GetServerByIdAsync(tool.ServerId, cancellationToken)
                ?? throw new InvalidOperationException("The MCP tool's server is unavailable.");
            if (!server.IsEnabled || server.Status != McpServerStatus.Healthy)
            {
                throw new InvalidOperationException("Connect the MCP server before enabling its tools.");
            }

            if (riskLevel != McpToolRiskLevel.ReadOnly)
            {
                var policy = await _approvalRepository.FindPolicyAsync(
                    workspaceId,
                    tool.Provider.Trim().ToLowerInvariant(),
                    tool.ToolName.Trim().ToLowerInvariant(),
                    cancellationToken);
                if (policy is null ||
                    !policy.IsEnabled ||
                    !PolicyCoversRisk(policy.MinimumRiskLevel, riskLevel))
                {
                    throw new InvalidOperationException(
                        "An enabled approval policy covering this tool's risk is required before enabling it.");
                }
            }
        }

        tool.RiskLevel = riskLevel;
        tool.Enabled = request.Enabled;
        await _gatewayRepository.UpdateToolAsync(tool, cancellationToken);
        return ToToolDto(tool);
    }

    private async Task DiscoverServerCoreAsync(McpServer server, CancellationToken cancellationToken)
    {
        var startedAtUtc = DateTime.UtcNow;
        var startedTimestamp = Stopwatch.GetTimestamp();
        server.Status = McpServerStatus.Connecting;
        server.LastError = null;
        server.UpdatedAt = startedAtUtc;
        await _gatewayRepository.UpdateServerAsync(server, cancellationToken);
        var run = new McpDiscoveryRun
        {
            WorkspaceId = server.WorkspaceId,
            ServerId = server.Id,
            StartedAtUtc = startedAtUtc,
        };
        try
        {
            server.Workspace = await _workspaceRepository.GetByIdAsync(
                server.WorkspaceId,
                cancellationToken) ?? throw new InvalidOperationException("The server workspace no longer exists.");
            var bearerToken = server.AuthType == "bearer"
                ? string.IsNullOrWhiteSpace(server.AuthTokenEncrypted)
                    ? throw new InvalidOperationException("A bearer token is not configured.")
                    : _credentialProtector.Unprotect(server.AuthTokenEncrypted)
                : null;
            var discoveredTools = await _remoteServerClient.DiscoverToolsAsync(
                server.BaseUrl,
                server.TransportType,
                bearerToken,
                cancellationToken);
            if (discoveredTools.Count > 200)
            {
                throw new McpRemoteServerException("The MCP server returned too many tools.");
            }

            var seenReferences = new HashSet<string>(StringComparer.Ordinal);
            foreach (var remoteTool in discoveredTools)
            {
                if (string.IsNullOrWhiteSpace(remoteTool.Name) ||
                    remoteTool.Name.Length > 100 ||
                    string.IsNullOrWhiteSpace(remoteTool.InputSchema))
                {
                    throw new McpRemoteServerException("The MCP server returned invalid tool metadata.");
                }

                using var inputSchema = System.Text.Json.JsonDocument.Parse(remoteTool.InputSchema);
                if (inputSchema.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object ||
                    !inputSchema.RootElement.TryGetProperty("type", out var schemaType) ||
                    schemaType.GetString() != "object")
                {
                    throw new McpRemoteServerException("The MCP server returned an invalid input schema.");
                }

                var handlerReference = $"remote:{remoteTool.Name}";
                if (!seenReferences.Add(handlerReference))
                {
                    throw new McpRemoteServerException("The MCP server returned duplicate tool names.");
                }
                var toolName = $"{server.Id:N}"[..8] + "__" + remoteTool.Name;
                var schemaVersion = ComputeToolVersion(remoteTool);
                var existing = server.Tools.FirstOrDefault(tool =>
                    string.Equals(tool.HandlerReference, handlerReference, StringComparison.Ordinal));
                if (existing is null)
                {
                    existing = new McpTool
                    {
                        WorkspaceId = server.WorkspaceId,
                        ServerId = server.Id,
                        Provider = server.Name,
                        ToolName = toolName,
                        Description = remoteTool.Description,
                        InputSchema = remoteTool.InputSchema,
                        OutputSchema = remoteTool.OutputSchema ?? "{}",
                        RequiredPermissions = "workspace:read,tool:invoke",
                        RiskLevel = McpToolRiskLevel.SensitiveWrite,
                        Enabled = false,
                        Version = schemaVersion,
                        HandlerReference = handlerReference,
                        Server = server,
                        Workspace = server.Workspace,
                    };
                    server.Tools.Add(existing);
                    await _gatewayRepository.AddToolAsync(existing, cancellationToken);
                }
                else
                {
                    if (!string.Equals(existing.Version, schemaVersion, StringComparison.Ordinal))
                    {
                        existing.RiskLevel = McpToolRiskLevel.SensitiveWrite;
                        existing.Enabled = false;
                    }
                    existing.Description = remoteTool.Description;
                    existing.InputSchema = remoteTool.InputSchema;
                    existing.OutputSchema = remoteTool.OutputSchema ?? "{}";
                    existing.Version = schemaVersion;
                    existing.DiscoveredAt = DateTime.UtcNow;
                    await _gatewayRepository.UpdateToolAsync(existing, cancellationToken);
                }
            }

            foreach (var staleTool in server.Tools.Where(tool =>
                         tool.HandlerReference.StartsWith("remote:", StringComparison.Ordinal) &&
                         !seenReferences.Contains(tool.HandlerReference)))
            {
                staleTool.Enabled = false;
                await _gatewayRepository.UpdateToolAsync(staleTool, cancellationToken);
            }

            run.Succeeded = true;
            run.DiscoveredToolCount = discoveredTools.Count;
            server.Status = McpServerStatus.Healthy;
            server.LastError = null;
            server.LastHeartbeatAt = DateTime.UtcNow;
        }
        catch (OperationCanceledException)
        {
            run.ErrorMessage = "MCP server discovery was cancelled.";
            server.Status = McpServerStatus.Degraded;
            server.LastError = run.ErrorMessage;
            throw;
        }
        catch (Exception exception) when (
            exception is McpRemoteServerException or
                HttpRequestException or
                IOException or
                TimeoutException or
                InvalidOperationException or
                CryptographicException or
                FormatException or
                System.Text.Json.JsonException)
        {
            run.ErrorMessage = "The MCP server could not be connected or its tools could not be discovered.";
            server.Status = McpServerStatus.Degraded;
            server.LastError = run.ErrorMessage;
        }
        finally
        {
            var completedAtUtc = DateTime.UtcNow;
            run.CompletedAtUtc = completedAtUtc;
            server.UpdatedAt = completedAtUtc;
            await _gatewayRepository.UpdateServerAsync(server, CancellationToken.None);
            await _gatewayRepository.AddDiscoveryRunAsync(run, CancellationToken.None);
            ToolMeshTelemetry.RecordMcpServerDiscovery(
                run.Succeeded ? "healthy" : "unhealthy",
                Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds);
        }
    }

    private static string ComputeToolVersion(McpRemoteToolDefinition tool)
    {
        var schema = $"{tool.Name}\n{tool.Description}\n{tool.InputSchema}\n{tool.OutputSchema}";
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(schema)))[..16];
    }

    private static McpServerDto ToServerDto(McpServer server) =>
        new(
            server.Id,
            server.WorkspaceId,
            server.Name,
            server.BaseUrl,
            server.TransportType,
            server.AuthType,
            server.IsEnabled,
            server.Status.ToString(),
            server.CreatedAt,
            server.UpdatedAt,
            server.LastHeartbeatAt,
            server.LastError);

    private static McpToolDto ToToolDto(McpTool tool) =>
        new(
            tool.Id,
            tool.WorkspaceId,
            tool.ServerId,
            tool.Provider,
            tool.ToolName,
            tool.Description,
            tool.InputSchema,
            tool.OutputSchema,
            tool.RequiredPermissions,
            tool.RiskLevel.ToString(),
            tool.Enabled,
            tool.DiscoveredAt,
            tool.Version,
            tool.HandlerReference);

    public async Task<McpClientRegistrationResult> RegisterClientAsync(Guid userId, Guid workspaceId, RegisterMcpClientRequest request, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        if (!IsAdministrator(membership.Role))
        {
            throw new UnauthorizedAccessException("Only workspace administrators can register MCP clients.");
        }

        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("An MCP client name is required.");
        }

        var clientId = Guid.NewGuid().ToString("N");
        var secret = GenerateClientSecret();
        var requestedScopes = string.IsNullOrWhiteSpace(request.AllowedScopes)
            ? new HashSet<string>([WorkspaceReadScope, ToolInvokeScope], StringComparer.Ordinal)
            : ParseScopes(request.AllowedScopes);
        if (requestedScopes.Count == 0 ||
            requestedScopes.Any(scope => scope is not WorkspaceReadScope and not ToolInvokeScope))
        {
            throw new InvalidOperationException("Only workspace:read and tool:invoke scopes are supported.");
        }

        var scopes = string.Join(",", requestedScopes.OrderBy(scope => scope, StringComparer.Ordinal));

        var client = new McpClient
        {
            WorkspaceId = workspaceId,
            CreatedByUserId = userId,
            Name = name,
            ClientId = clientId,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? name : request.DisplayName.Trim(),
            AllowedScopes = scopes,
            Status = McpClientStatus.Active,
            UpdatedAt = DateTime.UtcNow,
        };

        await _gatewayRepository.AddClientAsync(client, cancellationToken);
        await _gatewayRepository.AddClientCredentialAsync(new McpClientCredential
        {
            ClientId = client.Id,
            SecretHash = BCrypt.Net.BCrypt.HashPassword(secret),
            Scheme = "mcp-client-secret",
            ExpiresAt = DateTime.UtcNow.AddDays(30),
        }, cancellationToken);

        return new McpClientRegistrationResult(
            client.Id,
            client.WorkspaceId,
            client.Name,
            client.ClientId,
            secret,
            client.DisplayName,
            client.AllowedScopes,
            client.Status.ToString(),
            client.CreatedAt,
            client.UpdatedAt);
    }

    public async Task<IReadOnlyList<McpClientDto>> ListClientsAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        var clients = await _gatewayRepository.ListClientsAsync(workspaceId, cancellationToken);
        return clients.Select(client => new McpClientDto(
            client.Id,
            client.WorkspaceId,
            client.Name,
            client.ClientId,
            client.DisplayName,
            client.AllowedScopes,
            client.Status.ToString(),
            client.CreatedAt,
            client.UpdatedAt)).ToList();
    }

    public async Task<McpClientCredentialResult> RotateClientCredentialAsync(
        Guid userId,
        Guid workspaceId,
        string clientId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var client = await _gatewayRepository.GetClientByClientIdAsync(
            workspaceId,
            clientId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The MCP client was not found for this workspace.");
        if (client.Status != McpClientStatus.Active || client.RevokedAt is not null)
        {
            throw new InvalidOperationException("Only an active MCP client can rotate credentials.");
        }

        var now = DateTime.UtcNow;
        var expiresAt = now.AddDays(30);
        var secret = GenerateClientSecret();
        foreach (var credential in client.Credentials.Where(credential => credential.RevokedAt is null))
        {
            credential.RevokedAt = now;
        }

        client.UpdatedAt = now;
        // Add through the credential set rather than the tracked client's collection:
        // the credential's key is assigned client-side, so adding it via the navigation
        // made EF treat it as an existing row and issue an UPDATE that matched nothing.
        // One SaveChanges persists the revocations and the new credential atomically.
        await _gatewayRepository.AddClientCredentialAsync(
            new McpClientCredential
            {
                ClientId = client.Id,
                SecretHash = BCrypt.Net.BCrypt.HashPassword(secret),
                Scheme = "mcp-client-secret",
                CreatedAt = now,
                ExpiresAt = expiresAt,
            },
            cancellationToken);

        return new McpClientCredentialResult(client.ClientId, secret, now, expiresAt);
    }

    public async Task RevokeClientAsync(
        Guid userId,
        Guid workspaceId,
        string clientId,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        var client = await _gatewayRepository.GetClientByClientIdAsync(
            workspaceId,
            clientId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The MCP client was not found for this workspace.");

        var now = DateTime.UtcNow;
        client.Status = McpClientStatus.Revoked;
        client.RevokedAt ??= now;
        client.UpdatedAt = now;
        foreach (var credential in client.Credentials.Where(credential => credential.RevokedAt is null))
        {
            credential.RevokedAt = now;
        }

        await _gatewayRepository.UpdateClientAsync(client, cancellationToken);
    }

    public async Task<IReadOnlyList<McpToolDto>> ListToolsAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        var tools = await _gatewayRepository.ListToolsAsync(workspaceId, cancellationToken);
        return tools.Select(ToToolDto).ToList();
    }

    public async Task<InvokeMcpToolResult> InvokeToolAsync(Guid userId, Guid workspaceId, string clientId, string clientSecret, string toolName, Dictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        _ = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException("An MCP client ID is required.");
        }

        var client = await _gatewayRepository.GetClientByClientIdAsync(workspaceId, clientId, cancellationToken)
            ?? throw new InvalidOperationException("The MCP client was not found for this workspace.");
        EnsureActiveClient(client, workspaceId);
        if (string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new UnauthorizedAccessException("The MCP client secret is invalid or revoked.");
        }

        var credentials = await _gatewayRepository.GetClientCredentialsAsync(client.Id, cancellationToken);
        var now = DateTime.UtcNow;
        var validSecret = credentials.Any(credential =>
            credential.RevokedAt is null &&
            (credential.ExpiresAt is null || credential.ExpiresAt > now) &&
            BCrypt.Net.BCrypt.Verify(clientSecret, credential.SecretHash));
        if (!validSecret)
        {
            throw new UnauthorizedAccessException("The MCP client secret is invalid or revoked.");
        }

        var tool = await _gatewayRepository.GetToolByNameAsync(workspaceId, toolName, cancellationToken)
            ?? throw new InvalidOperationException("The requested MCP tool was not found for this workspace.");
        return await ExecuteToolAsync(
            client,
            tool,
            arguments,
            cancellationToken,
            actorUserId: userId);
    }

    public async Task<InvokeMcpToolResult> InvokeApprovedToolAsync(
        Guid userId,
        Guid workspaceId,
        Guid approvalRequestId,
        string provider,
        string riskLevel,
        string toolIdentifier,
        string argumentsJson,
        CancellationToken cancellationToken)
    {
        _ = await _workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

        var approvalRequest = await _approvalRepository.GetRequestAsync(
            workspaceId,
            approvalRequestId,
            cancellationToken);
        if (approvalRequest is null ||
            approvalRequest.Status != "Executing" ||
            approvalRequest.RequestedByUserId != userId ||
            approvalRequest.ExpiresAtUtc <= DateTime.UtcNow ||
            !string.Equals(approvalRequest.Provider, provider, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(approvalRequest.RiskLevel, riskLevel, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(approvalRequest.ToolIdentifier, toolIdentifier, StringComparison.Ordinal) ||
            !string.Equals(
                _credentialProtector.Unprotect(approvalRequest.ArgumentsEncrypted),
                argumentsJson,
                StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException(
                "A current, claimed approval for this exact operation is required.");
        }

        var approvalPolicy = await _approvalRepository.GetPolicyAsync(
            workspaceId,
            approvalRequest.PolicyId,
            cancellationToken);
        if (approvalPolicy is null ||
            !approvalPolicy.IsEnabled ||
            approvalPolicy.Version != approvalRequest.PolicyVersion ||
            !string.Equals(
                approvalPolicy.Provider,
                provider,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(
                approvalPolicy.Operation,
                toolIdentifier,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "The approval policy changed before the operation could execute.");
        }

        var tool = await _gatewayRepository.GetToolByNameAsync(
            workspaceId,
            toolIdentifier,
            cancellationToken)
            ?? throw new InvalidOperationException("The approved MCP tool is unavailable.");
        if (!tool.Enabled ||
            tool.RiskLevel == McpToolRiskLevel.ReadOnly ||
            !string.Equals(tool.Provider, provider, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(ToApprovalRisk(tool.RiskLevel), riskLevel, StringComparison.OrdinalIgnoreCase) ||
            !PolicyCoversRisk(approvalPolicy.MinimumRiskLevel, tool.RiskLevel))
        {
            throw new UnauthorizedAccessException(
                "The approved operation no longer matches an enabled writable MCP tool.");
        }

        var server = await _gatewayRepository.GetServerByIdAsync(tool.ServerId, cancellationToken);
        if (server is null ||
            server.WorkspaceId != workspaceId ||
            !server.IsEnabled ||
            server.Status != McpServerStatus.Healthy)
        {
            throw new InvalidOperationException("The approved MCP server is unavailable.");
        }

        var arguments = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(
            argumentsJson)
            ?? throw new InvalidOperationException("The approved tool arguments are invalid.");
        var validationError = McpInputSchemaValidator.Validate(tool.InputSchema, arguments);
        if (validationError is not null)
        {
            throw new InvalidOperationException(
                $"The approved tool arguments are no longer valid: {validationError}");
        }

        var clientId = $"approved-{approvalRequestId:N}";
        var client = await _gatewayRepository.GetClientByClientIdAsync(
            workspaceId,
            clientId,
            cancellationToken);
        if (client is null)
        {
            client = new McpClient
            {
                WorkspaceId = workspaceId,
                CreatedByUserId = userId,
                Name = "Approved operation executor",
                ClientId = clientId,
                DisplayName = "Approved operation",
                AllowedScopes = string.Join(
                    ",",
                    new[] { WorkspaceReadScope, ToolInvokeScope }
                        .Concat(ParseScopes(tool.RequiredPermissions))),
                Status = McpClientStatus.Active,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            };
            await _gatewayRepository.AddClientAsync(client, cancellationToken);
        }
        else
        {
            EnsureActiveClient(client, workspaceId);
            if (client.CreatedByUserId != userId)
            {
                throw new UnauthorizedAccessException(
                    "The approved operation executor does not belong to the requester.");
            }
        }

        return await ExecuteToolAsync(
            client,
            tool,
            arguments,
            cancellationToken,
            allowApprovedWrite: true,
            approvalRequestId: approvalRequestId,
            actorUserId: userId);
    }

    public async Task<IReadOnlyList<McpToolDto>> ListToolsForClientAsync(
        Guid clientId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var client = await _gatewayRepository.GetClientByIdAsync(clientId, cancellationToken)
            ?? throw new UnauthorizedAccessException("The MCP client is unavailable.");
        EnsureActiveClient(client, workspaceId);
        var scopes = ParseScopes(client.AllowedScopes);
        if (!scopes.Contains(ToolInvokeScope, StringComparer.Ordinal))
        {
            return [];
        }

        var tools = await _gatewayRepository.ListToolsAsync(workspaceId, cancellationToken);
        return tools
            .Where(tool =>
                tool.Enabled &&
                tool.RiskLevel == McpToolRiskLevel.ReadOnly &&
                ParseScopes(tool.RequiredPermissions).All(scope => scopes.Contains(scope, StringComparer.Ordinal)))
            .Select(ToToolDto)
            .ToList();
    }

    public async Task<InvokeMcpToolResult> InvokeToolForClientAsync(
        Guid clientId,
        Guid workspaceId,
        string toolName,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        var client = await _gatewayRepository.GetClientByIdAsync(clientId, cancellationToken)
            ?? throw new UnauthorizedAccessException("The MCP client is unavailable.");
        EnsureActiveClient(client, workspaceId);
        var tool = await _gatewayRepository.GetToolByNameAsync(workspaceId, toolName, cancellationToken)
            ?? throw new InvalidOperationException("The requested MCP tool was not found for this workspace.");
        return await ExecuteToolAsync(client, tool, arguments, cancellationToken);
    }

    private async Task<InvokeMcpToolResult> ExecuteToolAsync(
        McpClient client,
        McpTool tool,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken,
        bool allowApprovedWrite = false,
        Guid? approvalRequestId = null,
        Guid? actorUserId = null)
    {
        var startedAtUtc = DateTime.UtcNow;
        var startedTimestamp = Stopwatch.GetTimestamp();
        var outcome = "Failed";
        try
        {
            if (!tool.Enabled)
            {
                throw new InvalidOperationException("This MCP tool has been disabled.");
            }

            var clientScopes = ParseScopes(client.AllowedScopes);
            var requiredScopes = ParseScopes(tool.RequiredPermissions);
            if (!clientScopes.Contains(ToolInvokeScope, StringComparer.Ordinal) ||
                requiredScopes.Any(scope => !clientScopes.Contains(scope, StringComparer.Ordinal)))
            {
                throw new UnauthorizedAccessException("This client does not have permission to invoke the requested MCP tool.");
            }

            if (tool.RiskLevel != McpToolRiskLevel.ReadOnly && !allowApprovedWrite)
            {
                throw new UnauthorizedAccessException("Only read-only MCP tools can be invoked through this gateway.");
            }
            if (tool.RiskLevel == McpToolRiskLevel.ReadOnly && allowApprovedWrite)
            {
                throw new UnauthorizedAccessException(
                    "The approval execution path only accepts writable tools.");
            }

            var validationError = McpInputSchemaValidator.Validate(tool.InputSchema, arguments);
            if (validationError is not null)
            {
                throw new InvalidOperationException(validationError);
            }

            string resultContent;
            var succeeded = true;
            string? errorMessage = null;
            if (string.Equals(tool.HandlerReference, "ToolMeshMcpTools.GetWorkspaceSummary", StringComparison.Ordinal))
            {
                if (!arguments.TryGetValue("workspaceId", out var requestedWorkspaceId) ||
                    !TryReadGuid(requestedWorkspaceId, out var argumentWorkspaceId) ||
                    argumentWorkspaceId != client.WorkspaceId)
                {
                    throw new InvalidOperationException(
                        "The tool requires the authorized workspace ID as its workspaceId argument.");
                }

                var workspace = await _workspaceRepository.GetByIdAsync(
                    client.WorkspaceId,
                    cancellationToken) ?? throw new KeyNotFoundException("The workspace no longer exists.");
                resultContent = System.Text.Json.JsonSerializer.Serialize(new
                {
                    workspaceId = workspace.Id,
                    name = workspace.Name,
                    risk = ToRiskDescription(tool.RiskLevel),
                    status = "authorized",
                    invokedBy = client.ClientId,
                    source = "ToolMesh MCP Gateway",
                });
            }
            else if (tool.HandlerReference.StartsWith("remote:", StringComparison.Ordinal))
            {
                var server = await _gatewayRepository.GetServerByIdAsync(tool.ServerId, cancellationToken)
                    ?? throw new InvalidOperationException("The MCP server is unavailable.");
                if (!server.IsEnabled || server.Status != McpServerStatus.Healthy)
                {
                    throw new InvalidOperationException("The MCP server is not connected.");
                }
                var bearerToken = server.AuthType == "bearer"
                    ? string.IsNullOrWhiteSpace(server.AuthTokenEncrypted)
                        ? throw new InvalidOperationException("The MCP server credentials are unavailable.")
                        : _credentialProtector.Unprotect(server.AuthTokenEncrypted)
                    : null;
                var remoteResult = await _remoteServerClient.InvokeToolAsync(
                    server.BaseUrl,
                    server.TransportType,
                    bearerToken,
                    tool.HandlerReference["remote:".Length..],
                    arguments,
                    cancellationToken);
                resultContent = remoteResult.Content;
                if (remoteResult.IsError)
                {
                    succeeded = false;
                    errorMessage = "The remote MCP tool reported an error.";
                }
            }
            else
            {
                throw new InvalidOperationException("No execution handler is registered for this tool.");
            }

            var result = new InvokeMcpToolResult(
                tool.ToolName,
                resultContent,
                tool.RiskLevel.ToString(),
                succeeded,
                DateTime.UtcNow);
            outcome = succeeded ? "Succeeded" : "Failed";
            await RecordInvocationAsync(
                client,
                tool,
                succeeded,
                resultContent,
                errorMessage,
                startedAtUtc,
                cancellationToken);
            await RecordAuditEventAsync(
                client,
                tool,
                arguments,
                approvalRequestId,
                actorUserId,
                succeeded ? "Succeeded" : "Failed",
                succeeded ? null : "ToolInvocationFailed",
                startedAtUtc,
                cancellationToken);
            return result;
        }
        catch (OperationCanceledException)
        {
            outcome = "UnknownOutcome";
            await RecordAuditEventAsync(
                client,
                tool,
                arguments,
                approvalRequestId,
                actorUserId,
                "UnknownOutcome",
                "ExecutionCancelled",
                startedAtUtc,
                CancellationToken.None);
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await RecordInvocationAsync(
                client,
                tool,
                succeeded: false,
                resultSummary: null,
                errorMessage: SafeInvocationError(exception),
                startedAtUtc,
                cancellationToken);
            await RecordAuditEventAsync(
                client,
                tool,
                arguments,
                approvalRequestId,
                actorUserId,
                "Failed",
                ClassifyInvocationFailure(exception),
                startedAtUtc,
                cancellationToken);
            throw;
        }
        finally
        {
            ToolMeshTelemetry.RecordMcpInvocation(
                tool.HandlerReference.StartsWith("remote:", StringComparison.Ordinal) ? "remote" : "local",
                tool.RiskLevel.ToString(),
                outcome,
                Stopwatch.GetElapsedTime(startedTimestamp).TotalMilliseconds);
        }
    }

    private static void EnsureActiveClient(McpClient client, Guid workspaceId)
    {
        if (client.WorkspaceId != workspaceId ||
            client.Status != McpClientStatus.Active ||
            client.RevokedAt is not null)
        {
            throw new UnauthorizedAccessException("The MCP client is revoked, inactive, or outside this workspace.");
        }
    }

    private static string ToRiskDescription(McpToolRiskLevel riskLevel) =>
        riskLevel switch
        {
            McpToolRiskLevel.ReadOnly => "read-only",
            McpToolRiskLevel.LowRiskWrite => "low-risk-write",
            McpToolRiskLevel.SensitiveWrite => "sensitive-write",
            McpToolRiskLevel.Destructive => "destructive",
            _ => throw new ArgumentOutOfRangeException(nameof(riskLevel), riskLevel, null),
        };

    private static string ToApprovalRisk(McpToolRiskLevel riskLevel) =>
        riskLevel switch
        {
            McpToolRiskLevel.ReadOnly => "ReadOnly",
            McpToolRiskLevel.LowRiskWrite => "Low",
            McpToolRiskLevel.SensitiveWrite => "High",
            McpToolRiskLevel.Destructive => "Critical",
            _ => throw new ArgumentOutOfRangeException(nameof(riskLevel), riskLevel, null),
        };

    private static bool PolicyCoversRisk(string minimumRiskLevel, McpToolRiskLevel riskLevel)
    {
        var minimumRank = minimumRiskLevel.Trim().ToLowerInvariant() switch
        {
            "low" => 1,
            "medium" => 2,
            "high" => 3,
            "critical" => 4,
            _ => int.MaxValue,
        };
        var toolRank = riskLevel switch
        {
            McpToolRiskLevel.LowRiskWrite => 1,
            McpToolRiskLevel.SensitiveWrite => 3,
            McpToolRiskLevel.Destructive => 4,
            _ => 0,
        };
        return toolRank >= minimumRank;
    }

    public async Task<IReadOnlyList<McpInvocationDto>> ListInvocationHistoryAsync(
        Guid userId,
        Guid workspaceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new InvalidOperationException("Page must be positive and page size must be between 1 and 100.");
        }

        var invocations = await _gatewayRepository.ListInvocationsAsync(
            workspaceId,
            (page - 1) * pageSize,
            pageSize,
            cancellationToken);
        return invocations.Select(invocation => new McpInvocationDto(
            invocation.Id,
            invocation.WorkspaceId,
            invocation.ClientId,
            invocation.ToolName,
            invocation.RiskLevel.ToString(),
            invocation.Succeeded,
            invocation.ResultSummary,
            invocation.ErrorMessage,
            invocation.StartedAtUtc,
            invocation.CompletedAtUtc,
            invocation.DurationMilliseconds)).ToList();
    }

    public async Task<IReadOnlyList<McpDiscoveryRunDto>> ListDiscoveryHistoryAsync(
        Guid userId,
        Guid workspaceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await EnsureWorkspaceAdministratorAsync(userId, workspaceId, cancellationToken);
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new InvalidOperationException("Page must be positive and page size must be between 1 and 100.");
        }

        var runs = await _gatewayRepository.ListDiscoveryRunsAsync(
            workspaceId,
            checked((page - 1) * pageSize),
            pageSize,
            cancellationToken);
        return runs.Select(run => new McpDiscoveryRunDto(
            run.Id,
            run.WorkspaceId,
            run.ServerId,
            run.Succeeded,
            run.DiscoveredToolCount,
            run.ErrorMessage,
            run.StartedAtUtc,
            run.CompletedAtUtc)).ToList();
    }

    private async Task RecordInvocationAsync(
        McpClient client,
        McpTool tool,
        bool succeeded,
        string? resultSummary,
        string? errorMessage,
        DateTime startedAtUtc,
        CancellationToken cancellationToken)
    {
        var completedAtUtc = DateTime.UtcNow;
        await _gatewayRepository.AddInvocationAsync(new McpInvocation
        {
            WorkspaceId = client.WorkspaceId,
            ClientId = client.Id,
            ToolId = tool.Id,
            ToolName = tool.ToolName,
            RiskLevel = tool.RiskLevel,
            Succeeded = succeeded,
            ResultSummary = Truncate(resultSummary, 4000),
            ErrorMessage = Truncate(errorMessage, 1000),
            StartedAtUtc = startedAtUtc,
            CompletedAtUtc = completedAtUtc,
            DurationMilliseconds = (int)Math.Clamp(
                (completedAtUtc - startedAtUtc).TotalMilliseconds,
                0,
                int.MaxValue),
        }, cancellationToken);
    }

    private async Task RecordAuditEventAsync(
        McpClient client,
        McpTool tool,
        Dictionary<string, object?> arguments,
        Guid? approvalRequestId,
        Guid? actorUserId,
        string outcome,
        string? failureClassification,
        DateTime startedAtUtc,
        CancellationToken cancellationToken)
    {
        var completedAtUtc = DateTime.UtcNow;
        var argumentsJson = JsonSerializer.Serialize(arguments);
        var auditEvent = new AuditEvent
        {
            WorkspaceId = client.WorkspaceId,
            ActorUserId = actorUserId,
            McpClientId = client.Id,
            EventType = "McpToolInvocation",
            Action = "Invoked",
            TargetType = "McpTool",
            TargetResource = tool.ToolName,
            Provider = tool.Provider,
            Operation = Truncate(tool.ToolName, 120),
            ToolIdentifier = tool.ToolName,
            RedactedArgumentsJson = AuditDataRedactor.RedactJson(argumentsJson),
            PolicyDecision = outcome == "Succeeded"
                ? tool.RiskLevel == McpToolRiskLevel.ReadOnly ? "ReadOnlyAllowed" : "ApprovedWrite"
                : "DeniedOrFailed",
            ApprovalRequestId = approvalRequestId,
            Outcome = outcome,
            FailureClassification = failureClassification,
            RedactedDetailsJson = JsonSerializer.Serialize(new
            {
                riskLevel = tool.RiskLevel.ToString(),
                durationMilliseconds = (long)Math.Clamp(
                    (completedAtUtc - startedAtUtc).TotalMilliseconds,
                    0,
                    long.MaxValue),
            }),
            CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
            OccurredAtUtc = completedAtUtc,
        };
        await _auditRepository.AddAsync(auditEvent, cancellationToken);
    }

    private static string ClassifyInvocationFailure(Exception exception) =>
        exception switch
        {
            UnauthorizedAccessException => "AuthorizationDenied",
            InvalidOperationException => "ValidationOrExecutionFailure",
            KeyNotFoundException => "TargetNotFound",
            OperationCanceledException => "ExecutionCancelled",
            _ => "InvocationFailure",
        };

    private static string? Truncate(string? value, int maximumLength) =>
        value is { Length: > 0 } ? value[..Math.Min(value.Length, maximumLength)] : null;

    private static string SafeInvocationError(Exception exception) =>
        exception switch
        {
            UnauthorizedAccessException => "The MCP client is not authorized to invoke this tool.",
            InvalidOperationException => exception.Message,
            _ => "The MCP tool invocation failed.",
        };

    private static bool IsAdministrator(WorkspaceRole role)
    {
        return role == WorkspaceRole.Owner || role == WorkspaceRole.Administrator;
    }

    private async Task EnsureWorkspaceAdministratorAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var membership = await _workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken)
            ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");
        if (!IsAdministrator(membership.Role))
        {
            throw new UnauthorizedAccessException("Only workspace administrators can manage MCP clients.");
        }
    }

    private static HashSet<string> ParseScopes(string? scopes) =>
        (scopes ?? string.Empty)
            .Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);

    private static bool TryReadGuid(object? value, out Guid result)
    {
        var text = value switch
        {
            string stringValue => stringValue,
            System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.String } element =>
                element.GetString(),
            _ => null,
        };
        return Guid.TryParse(text, out result);
    }

    private static string GenerateClientSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        try
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static string NormalizeTransport(string? value)
    {
        var normalized = (value ?? "streamable-http").Trim();
        return normalized.ToLowerInvariant() switch
        {
            "http" or "streamable-http" => "streamable-http",
            "sse" => "sse",
            "stdio" => throw new InvalidOperationException(
                "STDIO servers require managed process configuration and are not enabled in this deployment."),
            _ => throw new InvalidOperationException("The selected MCP transport is not supported."),
        };
    }

    private static string NormalizeAuthType(string? value) =>
        (value ?? "bearer").Trim().ToLowerInvariant() switch
        {
            "none" => "none",
            "bearer" => "bearer",
            _ => throw new InvalidOperationException("Only bearer and unauthenticated MCP server access are supported."),
        };
}
