using Microsoft.EntityFrameworkCore;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;

namespace ToolMesh.Infrastructure.Persistence;

public sealed class EfAuditRepository(ToolMeshDbContext dbContext) :
    IAuditRepository,
    IAuditRetentionRepository
{
    public async Task<long> PruneExpiredAsync(
        int retentionDays,
        CancellationToken cancellationToken)
    {
        if (retentionDays is < 30 or > 3_650)
        {
            throw new ArgumentOutOfRangeException(
                nameof(retentionDays),
                "Audit retention must be between 30 and 3,650 days.");
        }

        return await dbContext.Database
            .SqlQuery<long>($"SELECT toolmesh_prune_audit_events({retentionDays}) AS \"Value\"")
            .SingleAsync(cancellationToken);
    }

    public async Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        dbContext.AuditEvents.Add(auditEvent);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<long> CountAsync(
        AuditEventFilter filter,
        CancellationToken cancellationToken) =>
        ApplyFilter(dbContext.AuditEvents.AsNoTracking(), filter)
            .LongCountAsync(cancellationToken);

    public async Task<IReadOnlyList<AuditEvent>> ListAsync(
        AuditEventFilter filter,
        int offset,
        int limit,
        CancellationToken cancellationToken) =>
        await ApplyFilter(dbContext.AuditEvents.AsNoTracking(), filter)
            .OrderByDescending(auditEvent => auditEvent.OccurredAtUtc)
            .ThenByDescending(auditEvent => auditEvent.Id)
            .Skip(offset)
            .Take(limit)
            .ToArrayAsync(cancellationToken);

    private static IQueryable<AuditEvent> ApplyFilter(
        IQueryable<AuditEvent> query,
        AuditEventFilter filter)
    {
        query = query.Where(auditEvent => auditEvent.WorkspaceId == filter.WorkspaceId);
        if (filter.ActorUserId is { } actorUserId)
        {
            query = query.Where(auditEvent => auditEvent.ActorUserId == actorUserId);
        }

        if (filter.EventType is { } eventType)
        {
            query = query.Where(auditEvent => auditEvent.EventType == eventType);
        }

        if (filter.Action is { } action)
        {
            query = query.Where(auditEvent => auditEvent.Action == action);
        }

        if (filter.CorrelationId is { } correlationId)
        {
            query = query.Where(auditEvent => auditEvent.CorrelationId == correlationId);
        }

        if (filter.FromUtc is { } fromUtc)
        {
            query = query.Where(auditEvent => auditEvent.OccurredAtUtc >= fromUtc);
        }

        if (filter.ToUtc is { } toUtc)
        {
            query = query.Where(auditEvent => auditEvent.OccurredAtUtc <= toUtc);
        }

        return query;
    }
}
