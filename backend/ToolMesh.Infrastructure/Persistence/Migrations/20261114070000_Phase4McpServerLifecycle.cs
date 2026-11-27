using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114070000_Phase4McpServerLifecycle")]
public sealed class Phase4McpServerLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AuthTokenEncrypted",
            table: "McpServers",
            type: "text",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "McpDiscoveryRuns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                ServerId = table.Column<Guid>(type: "uuid", nullable: false),
                StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Succeeded = table.Column<bool>(type: "boolean", nullable: false),
                DiscoveredToolCount = table.Column<int>(type: "integer", nullable: false),
                ErrorMessage = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_McpDiscoveryRuns", run => run.Id);
                table.ForeignKey(
                    name: "FK_McpDiscoveryRuns_McpServers_ServerId",
                    column: run => run.ServerId,
                    principalTable: "McpServers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_McpDiscoveryRuns_Workspaces_WorkspaceId",
                    column: run => run.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_McpDiscoveryRuns_ServerId",
            table: "McpDiscoveryRuns",
            column: "ServerId");
        migrationBuilder.CreateIndex(
            name: "IX_McpDiscoveryRuns_WorkspaceId_StartedAtUtc",
            table: "McpDiscoveryRuns",
            columns: new[] { "WorkspaceId", "StartedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "McpDiscoveryRuns");
        migrationBuilder.DropColumn(name: "AuthTokenEncrypted", table: "McpServers");
    }
}
