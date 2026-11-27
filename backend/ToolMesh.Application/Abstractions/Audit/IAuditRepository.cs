using ToolMesh.Application;
using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IAuditRepository
{
    Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken);

    Task<long> CountAsync(AuditEventFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEvent>> ListAsync(
        AuditEventFilter filter,
        int offset,
        int limit,
        CancellationToken cancellationToken);

}
