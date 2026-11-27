namespace ToolMesh.Application;

public sealed class AuthFlowOptions
{
    public string FrontendBaseUrl { get; set; } = "http://localhost:5173";
    public int EmailVerificationTokenHours { get; set; } = 24;
    public int PasswordResetTokenMinutes { get; set; } = 30;
}
