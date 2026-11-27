using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure;

public sealed class EfMcpGatewayRepository : IMcpGatewayRepository
{
    private readonly ToolMeshDbContext _dbContext;

    public EfMcpGatewayRepository(ToolMeshDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<McpServer?> GetServerByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.McpServers
            .Include(server => server.Tools)
            .FirstOrDefaultAsync(server => server.Id == id, cancellationToken);
    }

    public async Task<McpServer?> GetServerByNameAsync(Guid workspaceId, string name, CancellationToken cancellationToken)
    {
        return await _dbContext.McpServers
            .Include(server => server.Tools)
            .FirstOrDefaultAsync(server => server.WorkspaceId == workspaceId && server.Name == name, cancellationToken);
    }

    public async Task<IReadOnlyList<McpServer>> ListServersAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await _dbContext.McpServers
            .Include(server => server.Tools)
            .Where(server => server.WorkspaceId == workspaceId)
            .OrderByDescending(server => server.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<McpServer>> ListEnabledServersAsync(CancellationToken cancellationToken) =>
        await _dbContext.McpServers
            .Include(server => server.Tools)
            .Where(server => server.IsEnabled)
            .OrderBy(server => server.LastHeartbeatAt)
            .Take(10)
            .ToListAsync(cancellationToken);

    public async Task AddServerAsync(McpServer server, CancellationToken cancellationToken)
    {
        _dbContext.McpServers.Add(server);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateServerAsync(McpServer server, CancellationToken cancellationToken)
    {
        _dbContext.McpServers.Update(server);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<McpClient?> GetClientByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.McpClients
            .Include(client => client.Credentials)
            .FirstOrDefaultAsync(client => client.Id == id, cancellationToken);
    }

    public async Task<McpClient?> GetClientByClientIdAsync(Guid workspaceId, string clientId, CancellationToken cancellationToken)
    {
        return await _dbContext.McpClients
            .Include(client => client.Credentials)
            .FirstOrDefaultAsync(client => client.WorkspaceId == workspaceId && client.ClientId == clientId, cancellationToken);
    }

    public async Task<McpClient?> GetClientByClientIdAsync(string clientId, CancellationToken cancellationToken)
    {
        var matches = await _dbContext.McpClients
            .Include(client => client.Credentials)
            .Where(client => client.ClientId == clientId)
            .Take(2)
            .ToListAsync(cancellationToken);

        // Client IDs are generated as globally unique random values. Fail closed if
        // existing data ever contains an ambiguous ID across workspaces.
        return matches.Count == 1 ? matches[0] : null;
    }

    public async Task<IReadOnlyList<McpClient>> ListClientsAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await _dbContext.McpClients
            .Include(client => client.Credentials)
            .Where(client => client.WorkspaceId == workspaceId)
            .OrderByDescending(client => client.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task AddClientAsync(McpClient client, CancellationToken cancellationToken)
    {
        _dbContext.McpClients.Add(client);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateClientAsync(McpClient client, CancellationToken cancellationToken)
    {
        if (_dbContext.Entry(client).State == EntityState.Detached)
        {
            _dbContext.McpClients.Update(client);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddClientCredentialAsync(McpClientCredential credential, CancellationToken cancellationToken)
    {
        _dbContext.McpClientCredentials.Add(credential);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<McpClientCredential>> GetClientCredentialsAsync(Guid clientId, CancellationToken cancellationToken)
    {
        return await _dbContext.McpClientCredentials
            .Where(credential => credential.ClientId == clientId)
            .OrderByDescending(credential => credential.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<McpTool?> GetToolByNameAsync(Guid workspaceId, string toolName, CancellationToken cancellationToken)
    {
        return await _dbContext.McpTools
            .FirstOrDefaultAsync(tool => tool.WorkspaceId == workspaceId && tool.ToolName == toolName, cancellationToken);
    }

    public async Task<IReadOnlyList<McpTool>> ListToolsAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await _dbContext.McpTools
            .Where(tool => tool.WorkspaceId == workspaceId)
            .OrderBy(tool => tool.ToolName)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<McpInvocation>> ListInvocationsAsync(
        Guid workspaceId,
        int skip,
        int take,
        CancellationToken cancellationToken) =>
        await _dbContext.McpInvocations
            .AsNoTracking()
            .Where(invocation => invocation.WorkspaceId == workspaceId)
            .OrderByDescending(invocation => invocation.StartedAtUtc)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<McpDiscoveryRun>> ListDiscoveryRunsAsync(
        Guid workspaceId,
        int skip,
        int take,
        CancellationToken cancellationToken) =>
        await _dbContext.McpDiscoveryRuns
            .AsNoTracking()
            .Where(run => run.WorkspaceId == workspaceId)
            .OrderByDescending(run => run.StartedAtUtc)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task AddInvocationAsync(McpInvocation invocation, CancellationToken cancellationToken)
    {
        _dbContext.McpInvocations.Add(invocation);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddDiscoveryRunAsync(McpDiscoveryRun run, CancellationToken cancellationToken)
    {
        _dbContext.McpDiscoveryRuns.Add(run);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddToolAsync(McpTool tool, CancellationToken cancellationToken)
    {
        _dbContext.McpTools.Add(tool);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateToolAsync(McpTool tool, CancellationToken cancellationToken)
    {
        _dbContext.McpTools.Update(tool);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
