using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261117030000_Phase6RagEvaluations")]
public sealed class Phase6RagEvaluations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "KnowledgeRagEvaluations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CaseCount = table.Column<int>(type: "integer", nullable: false),
                ContextPrecisionAtK = table.Column<double>(type: "double precision", nullable: false),
                ContextRecallAtK = table.Column<double>(type: "double precision", nullable: false),
                MeanReciprocalRank = table.Column<double>(type: "double precision", nullable: false),
                CitationPrecision = table.Column<double>(type: "double precision", nullable: false),
                CitationRecall = table.Column<double>(type: "double precision", nullable: false),
                GroundedAnswerRate = table.Column<double>(type: "double precision", nullable: false),
                CaseResultsJson = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_KnowledgeRagEvaluations", x => x.Id);
                table.ForeignKey(
                    name: "FK_KnowledgeRagEvaluations_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_KnowledgeRagEvaluations_Workspaces_WorkspaceId",
                    column: x => x.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeRagEvaluations_UserId",
            table: "KnowledgeRagEvaluations",
            column: "UserId");
        migrationBuilder.CreateIndex(
            name: "IX_KnowledgeRagEvaluations_WorkspaceId_CreatedAtUtc",
            table: "KnowledgeRagEvaluations",
            columns: new[] { "WorkspaceId", "CreatedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "KnowledgeRagEvaluations");
    }
}
