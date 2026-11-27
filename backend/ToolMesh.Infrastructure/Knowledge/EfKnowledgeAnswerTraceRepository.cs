using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class EfKnowledgeAnswerTraceRepository(ToolMeshDbContext dbContext)
    : IKnowledgeAnswerTraceRepository
{
    public async Task<IReadOnlyList<KnowledgeRetrievalTrace>> ListRecentAsync(
        Guid workspaceId,
        Guid userId,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.KnowledgeRetrievalTraces
            .AsNoTracking()
            .Where(trace => trace.WorkspaceId == workspaceId && trace.UserId == userId)
            .Include(trace => trace.Citations)
            .OrderByDescending(trace => trace.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<Guid> RecordAsync(
        Guid workspaceId,
        Guid userId,
        bool isGrounded,
        string resultCode,
        IReadOnlyList<KnowledgeRetrievalTraceCitation> citations,
        CancellationToken cancellationToken)
    {
        var trace = new KnowledgeRetrievalTrace
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            IsGrounded = isGrounded,
            ResultCode = resultCode,
            Citations = citations.ToList()
        };
        dbContext.KnowledgeRetrievalTraces.Add(trace);
        await dbContext.SaveChangesAsync(cancellationToken);
        return trace.Id;
    }
}
