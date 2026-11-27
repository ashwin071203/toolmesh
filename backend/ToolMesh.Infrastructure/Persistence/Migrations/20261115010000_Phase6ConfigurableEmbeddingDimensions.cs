using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115010000_Phase6ConfigurableEmbeddingDimensions")]
public sealed class Phase6ConfigurableEmbeddingDimensions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // pgvector cannot build an HNSW index on a column without fixed dimensions,
        // so the ANN index is dropped and similarity search is exact.
        migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_KnowledgeDocumentChunks_Embedding\";");
        migrationBuilder.Sql(
            "ALTER TABLE \"KnowledgeDocumentChunks\" " +
            "ALTER COLUMN \"Embedding\" TYPE vector USING \"Embedding\"::vector;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "ALTER TABLE \"KnowledgeDocumentChunks\" " +
            "ALTER COLUMN \"Embedding\" TYPE vector(384) USING \"Embedding\"::vector(384);");
        migrationBuilder.Sql(
            "CREATE INDEX \"IX_KnowledgeDocumentChunks_Embedding\" " +
            "ON \"KnowledgeDocumentChunks\" USING hnsw (\"Embedding\" vector_cosine_ops);");
    }
}
