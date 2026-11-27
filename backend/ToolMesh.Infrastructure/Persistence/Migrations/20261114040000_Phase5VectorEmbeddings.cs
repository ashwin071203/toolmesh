using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261114040000_Phase5VectorEmbeddings")]
public sealed class Phase5VectorEmbeddings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Vector>(
            name: "Embedding",
            table: "KnowledgeDocumentChunks",
            type: "vector(384)",
            nullable: true);

        migrationBuilder.Sql(
            "CREATE INDEX \"IX_KnowledgeDocumentChunks_Embedding\" " +
            "ON \"KnowledgeDocumentChunks\" USING hnsw (\"Embedding\" vector_cosine_ops);");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX \"IX_KnowledgeDocumentChunks_Embedding\";");
        migrationBuilder.DropColumn(
            name: "Embedding",
            table: "KnowledgeDocumentChunks");
    }
}
