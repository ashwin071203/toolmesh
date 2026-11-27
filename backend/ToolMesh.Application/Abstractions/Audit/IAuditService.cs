namespace ToolMesh.Application.Interfaces;

public interface IAuditService
{
    Task<AuditEventPageDto> ListAsync(
        Guid userId,
        Guid workspaceId,
        AuditQueryRequest request,
        CancellationToken cancellationToken);

    Task<string> ExportCsvAsync(
        Guid userId,
        Guid workspaceId,
        AuditQueryRequest request,
        CancellationToken cancellationToken);
}
