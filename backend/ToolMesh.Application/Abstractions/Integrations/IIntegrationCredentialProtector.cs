namespace ToolMesh.Application.Interfaces;

public interface IIntegrationCredentialProtector
{
    bool IsConfigured { get; }
    void EnsureConfigured();
    string Protect(string credential);
    string Unprotect(string protectedCredential);
}
