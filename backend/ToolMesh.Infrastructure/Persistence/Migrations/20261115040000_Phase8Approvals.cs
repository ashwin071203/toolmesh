using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115040000_Phase8Approvals")]
public sealed class Phase8Approvals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApprovalPolicies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Provider = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                Operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                MinimumRiskLevel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false),
                IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalPolicies", policy => policy.Id);
                table.ForeignKey(
                    name: "FK_ApprovalPolicies_Users_CreatedByUserId",
                    column: policy => policy.CreatedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ApprovalPolicies_Workspaces_WorkspaceId",
                    column: policy => policy.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ApprovalRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                PolicyVersion = table.Column<int>(type: "integer", nullable: false),
                RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                AgentProfileId = table.Column<Guid>(type: "uuid", nullable: true),
                ExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                ExecutionStepId = table.Column<Guid>(type: "uuid", nullable: true),
                Provider = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                Operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                ToolIdentifier = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                TargetResource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                RiskLevel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ArgumentsEncrypted = table.Column<string>(type: "text", nullable: false),
                ArgumentsRedacted = table.Column<string>(type: "text", nullable: false),
                ExpectedEffect = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                OperationHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
                DecidedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalRequests", request => request.Id);
                table.ForeignKey(
                    name: "FK_ApprovalRequests_AgentExecutionSteps_ExecutionStepId",
                    column: request => request.ExecutionStepId,
                    principalTable: "AgentExecutionSteps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_ApprovalRequests_AgentExecutions_ExecutionId",
                    column: request => request.ExecutionId,
                    principalTable: "AgentExecutions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_ApprovalRequests_AgentProfiles_AgentProfileId",
                    column: request => request.AgentProfileId,
                    principalTable: "AgentProfiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_ApprovalRequests_ApprovalPolicies_PolicyId",
                    column: request => request.PolicyId,
                    principalTable: "ApprovalPolicies",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ApprovalRequests_Users_RequestedByUserId",
                    column: request => request.RequestedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ApprovalRequests_Workspaces_WorkspaceId",
                    column: request => request.WorkspaceId,
                    principalTable: "Workspaces",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ApprovalDecisions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ApprovalRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                Decision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                OperationHashVerified = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                DecidedAtUtc = table.Column<DateTime>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalDecisions", decision => decision.Id);
                table.ForeignKey(
                    name: "FK_ApprovalDecisions_ApprovalRequests_ApprovalRequestId",
                    column: decision => decision.ApprovalRequestId,
                    principalTable: "ApprovalRequests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ApprovalDecisions_Users_DecidedByUserId",
                    column: decision => decision.DecidedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ApprovalPolicies_CreatedByUserId",
            table: "ApprovalPolicies",
            column: "CreatedByUserId");
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalPolicies_WorkspaceId_Provider_Operation",
            table: "ApprovalPolicies",
            columns: new[] { "WorkspaceId", "Provider", "Operation" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalRequests_AgentProfileId",
            table: "ApprovalRequests",
            column: "AgentProfileId");
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalRequests_ExecutionId",
            table: "ApprovalRequests",
            column: "ExecutionId");
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalRequests_ExecutionStepId",
            table: "ApprovalRequests",
            column: "ExecutionStepId");
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalRequests_PolicyId",
            table: "ApprovalRequests",
            column: "PolicyId");
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalRequests_RequestedByUserId",
            table: "ApprovalRequests",
            column: "RequestedByUserId");
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalRequests_WorkspaceId_Status_CreatedAtUtc",
            table: "ApprovalRequests",
            columns: new[] { "WorkspaceId", "Status", "CreatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalDecisions_ApprovalRequestId",
            table: "ApprovalDecisions",
            column: "ApprovalRequestId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ApprovalDecisions_DecidedByUserId",
            table: "ApprovalDecisions",
            column: "DecidedByUserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ApprovalDecisions");
        migrationBuilder.DropTable(name: "ApprovalRequests");
        migrationBuilder.DropTable(name: "ApprovalPolicies");
    }
}
