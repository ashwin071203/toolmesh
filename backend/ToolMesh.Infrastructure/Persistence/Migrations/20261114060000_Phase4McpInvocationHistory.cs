using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114060000_Phase4McpInvocationHistory")]
public sealed class Phase4McpInvocationHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "McpInvocations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                ToolId = table.Column<Guid>(type: "uuid", nullable: false),
                ToolName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                RiskLevel = table.Column<int>(type: "integer", nullable: false),
                Succeeded = table.Column<bool>(type: "boolean", nullable: false),
                ResultSummary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                ErrorMessage = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                DurationMilliseconds = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_McpInvocations", invocation => invocation.Id);
                table.ForeignKey(
                    name: "FK_McpInvocations_McpClients_ClientId",
                    column: invocation => invocation.ClientId,
                    principalTable: "McpClients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_McpInvocations_McpTools_ToolId",
                    column: invocation => invocation.ToolId,
                    principalTable: "McpTools",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_McpInvocations_Workspaces_WorkspaceId",
                    column: invocation => invocation.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_McpInvocations_ClientId_StartedAtUtc",
            table: "McpInvocations",
            columns: new[] { "ClientId", "StartedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_McpInvocations_ToolId",
            table: "McpInvocations",
            column: "ToolId");
        migrationBuilder.CreateIndex(
            name: "IX_McpInvocations_WorkspaceId_StartedAtUtc",
            table: "McpInvocations",
            columns: new[] { "WorkspaceId", "StartedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "McpInvocations");
}
