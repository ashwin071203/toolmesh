using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261113000000_EnablePgVector")]
public sealed class EnablePgVector : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS vector;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "-- The pgvector extension is retained because other database objects may depend on it.");
    }
}
