using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114050000_Phase5DocumentMetadataAndAccess")]
public sealed class Phase5DocumentMetadataAndAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Category",
            table: "KnowledgeDocuments",
            type: "character varying(40)",
            maxLength: 40,
            nullable: false,
            defaultValue: "General");
        migrationBuilder.AddColumn<bool>(
            name: "IsCurrent",
            table: "KnowledgeDocuments",
            type: "boolean",
            nullable: false,
            defaultValue: true);
        migrationBuilder.AddColumn<bool>(
            name: "IsPrivate",
            table: "KnowledgeDocuments",
            type: "boolean",
            nullable: false,
            defaultValue: false);
        migrationBuilder.AddColumn<int>(
            name: "VersionNumber",
            table: "KnowledgeDocuments",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.Sql(
            """
            WITH ranked AS (
                SELECT "Id",
                       row_number() OVER (
                           PARTITION BY "WorkspaceId", "Name"
                           ORDER BY "CreatedAt", "Id")::integer AS version_number,
                       row_number() OVER (
                           PARTITION BY "WorkspaceId", "Name"
                           ORDER BY "CreatedAt" DESC, "Id" DESC) AS current_rank
                FROM "KnowledgeDocuments"
            )
            UPDATE "KnowledgeDocuments" AS document
            SET "VersionNumber" = ranked.version_number,
                "IsCurrent" = (ranked.current_rank = 1)
            FROM ranked
            WHERE document."Id" = ranked."Id";
            """);

        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_Category",
            table: "KnowledgeDocuments",
            columns: new[] { "WorkspaceId", "Category" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_Name_VersionNumber",
            table: "KnowledgeDocuments",
            columns: new[] { "WorkspaceId", "Name", "VersionNumber" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_Name",
            table: "KnowledgeDocuments",
            columns: new[] { "WorkspaceId", "Name" },
            unique: true,
            filter: "\"IsCurrent\" = TRUE");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_Category",
            table: "KnowledgeDocuments");
        migrationBuilder.DropIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_Name_VersionNumber",
            table: "KnowledgeDocuments");
        migrationBuilder.DropIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_Name",
            table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "Category", table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "IsCurrent", table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "IsPrivate", table: "KnowledgeDocuments");
        migrationBuilder.DropColumn(name: "VersionNumber", table: "KnowledgeDocuments");
    }
}
