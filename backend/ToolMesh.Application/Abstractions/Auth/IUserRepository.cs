using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken);
    Task<User?> GetByEmailVerificationTokenHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task<User?> GetByPasswordResetTokenHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task<bool> TryConsumeEmailVerificationTokenAsync(
        Guid userId,
        string tokenHash,
        DateTime nowUtc,
        CancellationToken cancellationToken);
    Task<bool> TryConsumePasswordResetTokenAsync(
        Guid userId,
        string tokenHash,
        DateTime nowUtc,
        CancellationToken cancellationToken);
    Task AddAsync(User user, CancellationToken cancellationToken);
    Task UpdateAsync(User user, CancellationToken cancellationToken);
}
