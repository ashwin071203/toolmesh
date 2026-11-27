using Microsoft.EntityFrameworkCore;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure;

public sealed class EfUserRepository : IUserRepository
{
    private readonly ToolMeshDbContext _dbContext;

    public EfUserRepository(ToolMeshDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);
    }

    public async Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(user => user.Email == email, cancellationToken);
    }

    public async Task<User?> GetByEmailVerificationTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(
            user => user.EmailVerificationTokenHash == tokenHash,
            cancellationToken);
    }

    public async Task<User?> GetByPasswordResetTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(
            user => user.PasswordResetTokenHash == tokenHash,
            cancellationToken);
    }

    public async Task<bool> TryConsumeEmailVerificationTokenAsync(
        Guid userId,
        string tokenHash,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Users
            .Where(user =>
                user.Id == userId &&
                !user.IsEmailVerified &&
                user.EmailVerificationTokenHash == tokenHash &&
                user.EmailVerificationTokenExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.EmailVerificationTokenHash, (string?)null)
                    .SetProperty(user => user.EmailVerificationTokenExpiresAtUtc, (DateTime?)null),
                cancellationToken) == 1;
    }

    public async Task<bool> TryConsumePasswordResetTokenAsync(
        Guid userId,
        string tokenHash,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        return await _dbContext.Users
            .Where(user =>
                user.Id == userId &&
                user.PasswordResetTokenHash == tokenHash &&
                user.PasswordResetTokenExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.PasswordResetTokenHash, (string?)null)
                    .SetProperty(user => user.PasswordResetTokenExpiresAtUtc, (DateTime?)null),
                cancellationToken) == 1;
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken)
    {
        _dbContext.Users.Add(user);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(User user, CancellationToken cancellationToken)
    {
        user.UpdatedAt = DateTime.UtcNow;
        _dbContext.Users.Update(user);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
