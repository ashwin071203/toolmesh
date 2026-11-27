using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);
    Task<IReadOnlyList<RefreshToken>> GetActiveForUserAsync(Guid userId, CancellationToken cancellationToken);
    Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken);
    Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken);
    Task<bool> TryRotateAsync(
        RefreshToken currentToken,
        RefreshToken replacementToken,
        DateTime rotatedAtUtc,
        CancellationToken cancellationToken);
}
