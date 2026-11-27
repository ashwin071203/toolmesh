using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace ToolMesh.API.Configuration;

public static class ProductionConfigurationValidator
{
    private const string DevelopmentJwtKey = "development-toolmesh-key-change-me";

    public static void Validate(bool isProduction, IConfiguration configuration)
    {
        if (!isProduction)
        {
            return;
        }

        var jwtKey = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) ||
            string.Equals(jwtKey, DevelopmentJwtKey, StringComparison.Ordinal) ||
            Encoding.UTF8.GetByteCount(jwtKey) < 32)
        {
            throw new InvalidOperationException(
                "Production requires a unique Jwt:Key containing at least 32 UTF-8 bytes.");
        }

        var encryptionKey = configuration["IntegrationCredentials:EncryptionKey"];
        byte[] decodedEncryptionKey;
        try
        {
            decodedEncryptionKey = Convert.FromBase64String(encryptionKey ?? string.Empty);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException(
                "Production requires IntegrationCredentials:EncryptionKey to be a base64-encoded 32-byte key.",
                exception);
        }

        var jwtKeyBytes = Encoding.UTF8.GetBytes(jwtKey);
        if (decodedEncryptionKey.Length != 32 ||
            CryptographicOperations.FixedTimeEquals(decodedEncryptionKey, jwtKeyBytes))
        {
            throw new InvalidOperationException(
                "Production requires a base64-encoded 32-byte IntegrationCredentials:EncryptionKey distinct from Jwt:Key.");
        }
    }
}
