using ToolMesh.Domain;

namespace ToolMesh.Application.Interfaces;

public interface IJwtTokenService
{
    string GenerateAccessToken(User user, IEnumerable<string> permissions);
    string GenerateRefreshToken();
    string HashToken(string rawToken);
}
