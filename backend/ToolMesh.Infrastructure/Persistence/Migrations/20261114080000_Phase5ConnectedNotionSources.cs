using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114080000_Phase5ConnectedNotionSources")]
public sealed class Phase5ConnectedNotionSources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "KnowledgeSources",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                IntegrationConnectionId = table.Column<Guid>(type: "uuid", nullable: true),
                Provider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                ProviderSourceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                SourceUri = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                SyncLeaseId = table.Column<Guid>(type: "uuid", nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                LastSyncedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ProviderModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                NextSyncAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                SyncLeaseExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeSources", source => source.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeSources_IntegrationConnections_IntegrationConnectionId",
                    column: source => source.IntegrationConnectionId,
                    principalTable: "IntegrationConnections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_KnowledgeSources_Users_UserId",
                    column: source => source.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_KnowledgeSources_Workspaces_WorkspaceId",
                    column: source => source.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddColumn<Guid>(
            name: "SourceId",
            table: "KnowledgeDocuments",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "SourceRecordId",
            table: "KnowledgeDocuments",
            type: "character varying(256)",
            maxLength: 256,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "SourceUri",
            table: "KnowledgeDocuments",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "ProviderModifiedAtUtc",
            table: "KnowledgeDocuments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_SourceId_SourceRecordId",
            table: "KnowledgeDocuments",
            columns: new[] { "SourceId", "SourceRecordId" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeSources_IntegrationConnectionId_ProviderSourceId",
            table: "KnowledgeSources",
            columns: new[] { "IntegrationConnectionId", "ProviderSourceId" },
            unique: true,
            filter: "\"IntegrationConnectionId\" IS NOT NULL");
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeSources_IsActive_NextSyncAtUtc",
            table: "KnowledgeSources",
            columns: new[] { "IsActive", "NextSyncAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeSources_UserId",
            table: "KnowledgeSources",
            column: "UserId");
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeSources_WorkspaceId_UserId",
            table: "KnowledgeSources",
            columns: new[] { "WorkspaceId", "UserId" });
        migrationBuilder.AddForeignKey(
            name: "FK_KnowledgeDocuments_KnowledgeSources_SourceId",
            table: "KnowledgeDocuments",
            column: "SourceId",
            principalTable: "KnowledgeSources",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_KnowledgeDocuments_KnowledgeSources_SourceId",
            table: "KnowledgeDocuments");
        migrationBuilder.DropTable(name: "KnowledgeSources");
        migrationBuilder.DropIndex(
            name: "IX_KnowledgeDocuments_SourceId_SourceRecordId",
            table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "ProviderModifiedAtUtc", table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "SourceId", table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "SourceRecordId", table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "SourceUri", table: "KnowledgeDocuments");
    }
}
