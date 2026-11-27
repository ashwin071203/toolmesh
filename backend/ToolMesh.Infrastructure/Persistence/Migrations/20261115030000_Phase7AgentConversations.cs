using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115030000_Phase7AgentConversations")]
public sealed class Phase7AgentConversations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AllowedToolNamesJson",
            table: "AgentProfiles",
            type: "jsonb",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.CreateTable(
            name: "AgentConversations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                AgentProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                Title = table.Column<string>(
                    type: "character varying(200)",
                    maxLength: 200,
                    nullable: false),
                ActiveExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentConversations", conversation => conversation.Id);
                table.ForeignKey(
                    name: "FK_AgentConversations_AgentProfiles_AgentProfileId",
                    column: conversation => conversation.AgentProfileId,
                    principalTable: "AgentProfiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AgentConversations_Users_UserId",
                    column: conversation => conversation.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AgentConversations_Workspaces_WorkspaceId",
                    column: conversation => conversation.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AgentExecutions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                AgentProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                TaskDescription = table.Column<string>(
                    type: "character varying(2000)",
                    maxLength: 2000,
                    nullable: false),
                Status = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                PlanSummaryJson = table.Column<string>(type: "jsonb", nullable: false),
                Result = table.Column<string>(
                    type: "character varying(12000)",
                    maxLength: 12000,
                    nullable: true),
                ErrorCode = table.Column<string>(
                    type: "character varying(80)",
                    maxLength: 80,
                    nullable: true),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                StartedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                CompletedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentExecutions", execution => execution.Id);
                table.ForeignKey(
                    name: "FK_AgentExecutions_AgentConversations_ConversationId",
                    column: execution => execution.ConversationId,
                    principalTable: "AgentConversations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AgentExecutions_AgentProfiles_AgentProfileId",
                    column: execution => execution.AgentProfileId,
                    principalTable: "AgentProfiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AgentExecutions_Users_UserId",
                    column: execution => execution.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_AgentExecutions_Workspaces_WorkspaceId",
                    column: execution => execution.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AgentConversationMessages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                ExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                Role = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                Content = table.Column<string>(
                    type: "character varying(12000)",
                    maxLength: 12000,
                    nullable: false),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentConversationMessages", message => message.Id);
                table.ForeignKey(
                    name: "FK_AgentConversationMessages_AgentConversations_ConversationId",
                    column: message => message.ConversationId,
                    principalTable: "AgentConversations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AgentConversationMessages_AgentExecutions_ExecutionId",
                    column: message => message.ExecutionId,
                    principalTable: "AgentExecutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "AgentExecutionSteps",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                Sequence = table.Column<int>(type: "integer", nullable: false),
                OperationType = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                Description = table.Column<string>(
                    type: "character varying(500)",
                    maxLength: 500,
                    nullable: false),
                ToolName = table.Column<string>(
                    type: "character varying(120)",
                    maxLength: 120,
                    nullable: true),
                Status = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                ResultSummary = table.Column<string>(
                    type: "character varying(4000)",
                    maxLength: 4000,
                    nullable: true),
                ErrorCode = table.Column<string>(
                    type: "character varying(80)",
                    maxLength: 80,
                    nullable: true),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                CompletedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AgentExecutionSteps", step => step.Id);
                table.ForeignKey(
                    name: "FK_AgentExecutionSteps_AgentExecutions_ExecutionId",
                    column: step => step.ExecutionId,
                    principalTable: "AgentExecutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AgentConversations_AgentProfileId",
            table: "AgentConversations",
            column: "AgentProfileId");
        migrationBuilder.CreateIndex(
            name: "IX_AgentConversations_WorkspaceId_UserId_UpdatedAtUtc",
            table: "AgentConversations",
            columns: new[] { "WorkspaceId", "UserId", "UpdatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_AgentExecutions_ConversationId_CreatedAtUtc",
            table: "AgentExecutions",
            columns: new[] { "ConversationId", "CreatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_AgentExecutions_UserId",
            table: "AgentExecutions",
            column: "UserId");
        migrationBuilder.CreateIndex(
            name: "IX_AgentExecutions_WorkspaceId_CreatedAtUtc",
            table: "AgentExecutions",
            columns: new[] { "WorkspaceId", "CreatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_AgentConversationMessages_ConversationId_CreatedAtUtc",
            table: "AgentConversationMessages",
            columns: new[] { "ConversationId", "CreatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_AgentConversationMessages_ExecutionId",
            table: "AgentConversationMessages",
            column: "ExecutionId");
        migrationBuilder.CreateIndex(
            name: "IX_AgentExecutionSteps_ExecutionId_Sequence",
            table: "AgentExecutionSteps",
            columns: new[] { "ExecutionId", "Sequence" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AgentConversationMessages");
        migrationBuilder.DropTable(name: "AgentExecutionSteps");
        migrationBuilder.DropTable(name: "AgentExecutions");
        migrationBuilder.DropTable(name: "AgentConversations");
        migrationBuilder.DropColumn(
            name: "AllowedToolNamesJson",
            table: "AgentProfiles");
    }
}
