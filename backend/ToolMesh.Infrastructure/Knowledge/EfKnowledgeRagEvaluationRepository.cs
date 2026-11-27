using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class EfKnowledgeRagEvaluationRepository(ToolMeshDbContext dbContext)
    : IKnowledgeRagEvaluationRepository
{
    public async Task<KnowledgeRagEvaluation> AddAsync(
        KnowledgeRagEvaluation evaluation,
        CancellationToken cancellationToken)
    {
        dbContext.KnowledgeRagEvaluations.Add(evaluation);
        await dbContext.SaveChangesAsync(cancellationToken);
        return evaluation;
    }

    public async Task<IReadOnlyList<KnowledgeRagEvaluation>> ListAsync(
        Guid workspaceId,
        int limit,
        CancellationToken cancellationToken)
    {
        return await dbContext.KnowledgeRagEvaluations
            .AsNoTracking()
            .Where(evaluation => evaluation.WorkspaceId == workspaceId)
            .OrderByDescending(evaluation => evaluation.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }
}
