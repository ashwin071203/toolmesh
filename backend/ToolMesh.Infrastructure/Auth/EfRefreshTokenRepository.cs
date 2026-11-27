using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure;

public sealed class EfRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly ToolMeshDbContext _dbContext;

    public EfRefreshTokenRepository(ToolMeshDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return await _dbContext.RefreshTokens
            .Include(token => token.User)
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await _dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null && token.ExpiresAt > DateTime.UtcNow)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken)
    {
        _dbContext.RefreshTokens.Add(refreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken)
    {
        _dbContext.RefreshTokens.Update(refreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryRotateAsync(
        RefreshToken currentToken,
        RefreshToken replacementToken,
        DateTime rotatedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var updatedCount = await _dbContext.RefreshTokens
            .Where(token =>
                token.Id == currentToken.Id &&
                token.TokenHash == currentToken.TokenHash &&
                token.RevokedAt == null &&
                token.ExpiresAt > rotatedAtUtc)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(token => token.RevokedAt, rotatedAtUtc)
                .SetProperty(token => token.RevokedByIp, currentToken.RevokedByIp)
                .SetProperty(token => token.ReplacedByTokenHash, replacementToken.TokenHash),
                cancellationToken);

        if (updatedCount != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        _dbContext.RefreshTokens.Add(replacementToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        currentToken.RevokedAt = rotatedAtUtc;
        currentToken.ReplacedByTokenHash = replacementToken.TokenHash;
        return true;
    }
}
