using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261117010000_BoundedKnowledgeSourceRetries")]
public sealed class BoundedKnowledgeSourceRetries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "SyncFailureCount",
            table: "KnowledgeSources",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SyncFailureCount",
            table: "KnowledgeSources");
    }
}
