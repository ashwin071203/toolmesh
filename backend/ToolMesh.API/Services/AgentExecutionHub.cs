using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.API.Services;

[Authorize]
public sealed class AgentExecutionHub(IWorkspaceRepository workspaceRepository) : Hub
{
    public async Task JoinWorkspace(Guid workspaceId)
    {
        var userIdValue = Context.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ??
            Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId) ||
            await workspaceRepository.GetMembershipAsync(workspaceId, userId, Context.ConnectionAborted) is null)
        {
            throw new HubException("Workspace access is not available.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetWorkspaceUserGroup(workspaceId, userId));
    }

    public static string GetWorkspaceUserGroup(Guid workspaceId, Guid userId) =>
        $"workspace:{workspaceId:N}:user:{userId:N}";
}

public sealed class SignalRAgentExecutionEventPublisher(
    IHubContext<AgentExecutionHub> hub,
    IWorkspaceRepository workspaceRepository,
    ILogger<SignalRAgentExecutionEventPublisher> logger) : IAgentExecutionEventPublisher
{
    public async Task PublishAsync(
        AgentExecutionStatusUpdate update,
        CancellationToken cancellationToken)
    {
        try
        {
            if (await workspaceRepository.GetMembershipAsync(
                    update.WorkspaceId,
                    update.UserId,
                    cancellationToken) is null)
            {
                return;
            }

            await hub.Clients.Group(AgentExecutionHub.GetWorkspaceUserGroup(
                    update.WorkspaceId,
                    update.UserId))
                .SendAsync("ExecutionUpdated", update, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Could not publish agent execution update for execution {ExecutionId}.",
                update.ExecutionId);
        }
    }

    public async Task PublishResponseChunkAsync(
        AgentExecutionResponseChunk chunk,
        CancellationToken cancellationToken)
    {
        try
        {
            if (await workspaceRepository.GetMembershipAsync(
                    chunk.WorkspaceId,
                    chunk.UserId,
                    cancellationToken) is null)
            {
                return;
            }

            await hub.Clients.Group(AgentExecutionHub.GetWorkspaceUserGroup(
                    chunk.WorkspaceId,
                    chunk.UserId))
                .SendAsync("AssistantResponseChunk", chunk, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Could not publish agent response chunk for execution {ExecutionId}.",
                chunk.ExecutionId);
        }
    }
}

public sealed class SignalRWorkspaceNotificationPublisher(
    IHubContext<AgentExecutionHub> hub,
    IWorkspaceRepository workspaceRepository,
    ILogger<SignalRWorkspaceNotificationPublisher> logger) : IWorkspaceNotificationPublisher
{
    public async Task PublishAsync(
        WorkspaceNotification notification,
        Guid recipientUserId,
        bool notifyWorkspaceAdministrators,
        CancellationToken cancellationToken)
    {
        try
        {
            var members = await workspaceRepository.GetMembersAsync(
                notification.WorkspaceId,
                cancellationToken);
            foreach (var member in members
                         .Where(member =>
                             member.UserId == recipientUserId ||
                             notifyWorkspaceAdministrators &&
                             member.Role is WorkspaceRole.Owner or WorkspaceRole.Administrator)
                         .DistinctBy(member => member.UserId))
            {
                await hub.Clients.Group(AgentExecutionHub.GetWorkspaceUserGroup(
                        notification.WorkspaceId,
                        member.UserId))
                    .SendAsync("WorkspaceNotificationUpdated", notification, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Could not publish workspace notification {EventType} for workspace {WorkspaceId}.",
                notification.EventType,
                notification.WorkspaceId);
        }
    }
}

public sealed class SubjectClaimUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ??
        connection.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}
