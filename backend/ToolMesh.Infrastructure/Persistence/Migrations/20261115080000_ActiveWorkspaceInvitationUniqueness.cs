using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115080000_ActiveWorkspaceInvitationUniqueness")]
public sealed class ActiveWorkspaceInvitationUniqueness : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_WorkspaceInvitations_WorkspaceId_Email",
            table: "WorkspaceInvitations");

        migrationBuilder.CreateIndex(
            name: "IX_WorkspaceInvitations_WorkspaceId_Email",
            table: "WorkspaceInvitations",
            columns: new[] { "WorkspaceId", "Email" },
            unique: true,
            filter: "\"Status\" = 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_WorkspaceInvitations_WorkspaceId_Email",
            table: "WorkspaceInvitations");

        migrationBuilder.CreateIndex(
            name: "IX_WorkspaceInvitations_WorkspaceId_Email",
            table: "WorkspaceInvitations",
            columns: new[] { "WorkspaceId", "Email" },
            unique: true);
    }
}
