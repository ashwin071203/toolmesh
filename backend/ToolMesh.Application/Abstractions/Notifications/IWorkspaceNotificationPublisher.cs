namespace ToolMesh.Application.Interfaces;

public sealed record WorkspaceNotification(
    Guid WorkspaceId,
    string EventType,
    Guid ResourceId,
    string Status,
    DateTime OccurredAtUtc);

public interface IWorkspaceNotificationPublisher
{
    Task PublishAsync(
        WorkspaceNotification notification,
        Guid recipientUserId,
        bool notifyWorkspaceAdministrators,
        CancellationToken cancellationToken);
}
