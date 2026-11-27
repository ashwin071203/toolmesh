namespace ToolMesh.Application;

public class JwtOptions
{
    public string Issuer { get; set; } = "ToolMesh";
    public string Audience { get; set; } = "ToolMesh-Users";
    public string Key { get; set; } = "development-toolmesh-key-change-me";
    public int AccessTokenMinutes { get; set; } = 60;
    public int RefreshTokenDays { get; set; } = 14;
}
