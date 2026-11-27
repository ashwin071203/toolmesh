using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114090000_Phase6RetrievalTraces")]
public sealed class Phase6RetrievalTraces : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "KnowledgeRetrievalTraces",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                IsGrounded = table.Column<bool>(type: "boolean", nullable: false),
                ResultCode = table.Column<string>(
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeRetrievalTraces", trace => trace.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeRetrievalTraces_Users_UserId",
                    column: trace => trace.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_KnowledgeRetrievalTraces_Workspaces_WorkspaceId",
                    column: trace => trace.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "KnowledgeRetrievalTraceCitations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TraceId = table.Column<Guid>(type: "uuid", nullable: false),
                CitationId = table.Column<string>(
                    type: "character varying(10)",
                    maxLength: 10,
                    nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                SourceType = table.Column<string>(
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: false),
                SourceId = table.Column<string>(
                    type: "character varying(256)",
                    maxLength: 256,
                    nullable: false),
                ChunkOrdinal = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeRetrievalTraceCitations", citation => citation.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeRetrievalTraceCitations_KnowledgeRetrievalTraces_TraceId",
                    column: citation => citation.TraceId,
                    principalTable: "KnowledgeRetrievalTraces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeRetrievalTraces_UserId",
            table: "KnowledgeRetrievalTraces",
            column: "UserId");
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeRetrievalTraces_WorkspaceId_CreatedAtUtc",
            table: "KnowledgeRetrievalTraces",
            columns: new[] { "WorkspaceId", "CreatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeRetrievalTraceCitations_TraceId_CitationId",
            table: "KnowledgeRetrievalTraceCitations",
            columns: new[] { "TraceId", "CitationId" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "KnowledgeRetrievalTraceCitations");
        migrationBuilder.DropTable(name: "KnowledgeRetrievalTraces");
    }
}
