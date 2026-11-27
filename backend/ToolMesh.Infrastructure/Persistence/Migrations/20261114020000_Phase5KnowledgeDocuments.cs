using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114020000_Phase5KnowledgeDocuments")]
public sealed class Phase5KnowledgeDocuments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "KnowledgeDocuments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                UploadedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ObjectKey = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                ProcessingError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                IndexedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeDocuments", document => document.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeDocuments_Users_UploadedByUserId",
                    column: document => document.UploadedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_KnowledgeDocuments_Workspaces_WorkspaceId",
                    column: document => document.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "KnowledgeDocumentChunks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                Content = table.Column<string>(type: "text", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeDocumentChunks", chunk => chunk.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeDocumentChunks_KnowledgeDocuments_DocumentId",
                    column: chunk => chunk.DocumentId,
                    principalTable: "KnowledgeDocuments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_KnowledgeDocumentChunks_Workspaces_WorkspaceId",
                    column: chunk => chunk.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "KnowledgeIngestionJobs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                AttemptCount = table.Column<int>(type: "integer", nullable: false),
                AvailableAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                LeaseExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeIngestionJobs", job => job.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeIngestionJobs_KnowledgeDocuments_DocumentId",
                    column: job => job.DocumentId,
                    principalTable: "KnowledgeDocuments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_KnowledgeIngestionJobs_Workspaces_WorkspaceId",
                    column: job => job.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_Sha256",
            table: "KnowledgeDocuments",
            column: "Sha256");
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_UploadedByUserId",
            table: "KnowledgeDocuments",
            column: "UploadedByUserId");
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocuments_WorkspaceId_CreatedAt",
            table: "KnowledgeDocuments",
            columns: new[] { "WorkspaceId", "CreatedAt" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocumentChunks_DocumentId_Ordinal",
            table: "KnowledgeDocumentChunks",
            columns: new[] { "DocumentId", "Ordinal" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeDocumentChunks_WorkspaceId_DocumentId",
            table: "KnowledgeDocumentChunks",
            columns: new[] { "WorkspaceId", "DocumentId" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeIngestionJobs_DocumentId",
            table: "KnowledgeIngestionJobs",
            column: "DocumentId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeIngestionJobs_Status_AvailableAtUtc",
            table: "KnowledgeIngestionJobs",
            columns: new[] { "Status", "AvailableAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeIngestionJobs_WorkspaceId",
            table: "KnowledgeIngestionJobs",
            column: "WorkspaceId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "KnowledgeDocumentChunks");
        migrationBuilder.DropTable(name: "KnowledgeIngestionJobs");
        migrationBuilder.DropTable(name: "KnowledgeDocuments");
    }
}
