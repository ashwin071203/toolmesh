using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261113030000_Phase4McpGateway")]
public partial class Phase4McpGateway : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "McpServers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                BaseUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, defaultValue: ""),
                TransportType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                AuthType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, defaultValue: "bearer"),
                IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                LastError = table.Column<string>(type: "text", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                LastHeartbeatAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_McpServers", x => x.Id);
                table.ForeignKey(
                    name: "FK_McpServers_Users_CreatedByUserId",
                    column: x => x.CreatedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_McpServers_Workspaces_WorkspaceId",
                    column: x => x.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_McpServers_CreatedByUserId",
            table: "McpServers",
            column: "CreatedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_McpServers_WorkspaceId_Name",
            table: "McpServers",
            columns: new[] { "WorkspaceId", "Name" },
            unique: true);

        migrationBuilder.CreateTable(
            name: "McpClients",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                ClientId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                DisplayName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                AllowedScopes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_McpClients", x => x.Id);
                table.ForeignKey(
                    name: "FK_McpClients_Users_CreatedByUserId",
                    column: x => x.CreatedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_McpClients_Workspaces_WorkspaceId",
                    column: x => x.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_McpClients_CreatedByUserId",
            table: "McpClients",
            column: "CreatedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_McpClients_WorkspaceId_ClientId",
            table: "McpClients",
            columns: new[] { "WorkspaceId", "ClientId" },
            unique: true);

        migrationBuilder.CreateTable(
            name: "McpClientCredentials",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                SecretHash = table.Column<string>(type: "text", nullable: false),
                Scheme = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_McpClientCredentials", x => x.Id);
                table.ForeignKey(
                    name: "FK_McpClientCredentials_McpClients_ClientId",
                    column: x => x.ClientId,
                    principalTable: "McpClients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_McpClientCredentials_ClientId",
            table: "McpClientCredentials",
            column: "ClientId");

        migrationBuilder.CreateTable(
            name: "McpTools",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                ServerId = table.Column<Guid>(type: "uuid", nullable: false),
                IntegrationId = table.Column<Guid>(type: "uuid", nullable: true),
                Provider = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                ToolName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, defaultValue: ""),
                InputSchema = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "{}"),
                OutputSchema = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "{}"),
                RequiredPermissions = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                RiskLevel = table.Column<int>(type: "integer", nullable: false),
                Enabled = table.Column<bool>(type: "boolean", nullable: false),
                DiscoveredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                HandlerReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_McpTools", x => x.Id);
                table.ForeignKey(
                    name: "FK_McpTools_McpServers_ServerId",
                    column: x => x.ServerId,
                    principalTable: "McpServers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_McpTools_Workspaces_WorkspaceId",
                    column: x => x.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_McpTools_ServerId",
            table: "McpTools",
            column: "ServerId");

        migrationBuilder.CreateIndex(
            name: "IX_McpTools_WorkspaceId_ToolName",
            table: "McpTools",
            columns: new[] { "WorkspaceId", "ToolName" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "McpClientCredentials");

        migrationBuilder.DropTable(
            name: "McpTools");

        migrationBuilder.DropTable(
            name: "McpClients");

        migrationBuilder.DropTable(
            name: "McpServers");
    }
}
