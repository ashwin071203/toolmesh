using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Integrations;

public sealed class AesIntegrationCredentialProtector : IIntegrationCredentialProtector
{
    private const string Prefix = "toolmesh-v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[]? _key;

    public AesIntegrationCredentialProtector(IConfiguration configuration)
    {
        var configuredKey = configuration["IntegrationCredentials:EncryptionKey"];
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return;
        }

        try
        {
            _key = Convert.FromBase64String(configuredKey);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException(
                "IntegrationCredentials:EncryptionKey must be a base64-encoded 32-byte key.",
                exception);
        }

        if (_key.Length != 32)
        {
            throw new InvalidOperationException(
                "IntegrationCredentials:EncryptionKey must be a base64-encoded 32-byte key.");
        }
    }

    public bool IsConfigured => _key is not null;

    public string Protect(string credential)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(credential);
        EnsureConfigured();
        var key = Key;
        var plaintext = Encoding.UTF8.GetBytes(credential);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

            var payload = new byte[NonceSize + TagSize + ciphertext.Length];
            nonce.CopyTo(payload, 0);
            tag.CopyTo(payload, NonceSize);
            ciphertext.CopyTo(payload, NonceSize + TagSize);
            return Prefix + Convert.ToBase64String(payload);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public string Unprotect(string protectedCredential)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedCredential);
        if (!protectedCredential.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new IntegrationCredentialRequiresReauthorizationException(
                "This connection uses an unsupported credential format and must be authorized again.");
        }

        EnsureConfigured();
        var key = Key;
        byte[] payload;
        try
        {
            payload = Convert.FromBase64String(protectedCredential[Prefix.Length..]);
        }
        catch (FormatException exception)
        {
            throw new CryptographicException("The stored integration credential is invalid.", exception);
        }

        if (payload.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("The stored integration credential is incomplete.");
        }

        var nonce = payload.AsSpan(0, NonceSize);
        var tag = payload.AsSpan(NonceSize, TagSize);
        var ciphertext = payload.AsSpan(NonceSize + TagSize);
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    public void EnsureConfigured()
    {
        _ = Key;
    }

    private byte[] Key => _key ?? throw new InvalidOperationException(
        "Configure IntegrationCredentials:EncryptionKey before using GitHub integration credentials.");
}
