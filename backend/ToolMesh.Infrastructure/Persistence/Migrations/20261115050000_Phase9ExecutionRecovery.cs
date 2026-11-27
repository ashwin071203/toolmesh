using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115050000_Phase9ExecutionRecovery")]
public sealed class Phase9ExecutionRecovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ExecutionPlanEncrypted",
            table: "AgentExecutions",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RecoveryAttempts",
            table: "AgentExecutions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTime>(
            name: "RecoveryAvailableAtUtc",
            table: "AgentExecutions",
            type: "timestamp with time zone",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ExecutionPlanEncrypted",
            table: "AgentExecutions");

        migrationBuilder.DropColumn(
            name: "RecoveryAttempts",
            table: "AgentExecutions");

        migrationBuilder.DropColumn(
            name: "RecoveryAvailableAtUtc",
            table: "AgentExecutions");
    }
}
