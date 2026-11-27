using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114010000_Phase3GitHubTokenLifecycle")]
public sealed class Phase3GitHubTokenLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "AccessTokenExpiresAtUtc",
            table: "IntegrationConnections",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "RefreshTokenExpiresAtUtc",
            table: "IntegrationConnections",
            type: "timestamp with time zone",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AccessTokenExpiresAtUtc",
            table: "IntegrationConnections");

        migrationBuilder.DropColumn(
            name: "RefreshTokenExpiresAtUtc",
            table: "IntegrationConnections");
    }
}
