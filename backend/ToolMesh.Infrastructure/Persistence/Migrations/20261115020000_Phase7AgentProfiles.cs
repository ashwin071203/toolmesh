using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115020000_Phase7AgentProfiles")]
public sealed class Phase7AgentProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AgentProfiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                Instructions = table.Column<string>(type: "text", nullable: false),
                ModelProvider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                ModelName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Temperature = table.Column<double>(type: "double precision", nullable: false),
                MaximumTokens = table.Column<int>(type: "integer", nullable: false),
                MaximumToolCalls = table.Column<int>(type: "integer", nullable: false),
                MaximumIterations = table.Column<int>(type: "integer", nullable: false),
                ExecutionTimeoutSeconds = table.Column<int>(type: "integer", nullable: false),
                IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentProfiles", profile => profile.Id);
                table.ForeignKey(
                    name: "FK_AgentProfiles_Users_CreatedByUserId",
                    column: profile => profile.CreatedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AgentProfiles_Workspaces_WorkspaceId",
                    column: profile => profile.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AgentProfiles_CreatedByUserId",
            table: "AgentProfiles",
            column: "CreatedByUserId");
        migrationBuilder.CreateIndex(
            name: "IX_AgentProfiles_WorkspaceId_Name",
            table: "AgentProfiles",
            columns: new[] { "WorkspaceId", "Name" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "AgentProfiles");
}
