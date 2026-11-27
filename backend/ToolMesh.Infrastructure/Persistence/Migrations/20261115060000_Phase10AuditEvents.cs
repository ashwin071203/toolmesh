using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ToolMesh.Infrastructure.Persistence;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261115060000_Phase10AuditEvents")]
public sealed class Phase10AuditEvents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                McpClientId = table.Column<Guid>(type: "uuid", nullable: true),
                AgentProfileId = table.Column<Guid>(type: "uuid", nullable: true),
                ExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: true),
                EventType = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                Action = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                TargetType = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                TargetResource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Provider = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                Operation = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                ToolIdentifier = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                RedactedArgumentsJson = table.Column<string>(type: "jsonb", nullable: false),
                RetrievedSourceReferencesJson = table.Column<string>(type: "jsonb", nullable: false),
                PolicyDecision = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                ApprovalRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                PolicyVersion = table.Column<int>(type: "integer", nullable: true),
                Outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                FailureClassification = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                RedactedDetailsJson = table.Column<string>(type: "jsonb", nullable: false),
                CorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEvents", auditEvent => auditEvent.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEvents_WorkspaceId_OccurredAtUtc",
            table: "AuditEvents",
            columns: new[] { "WorkspaceId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEvents_WorkspaceId_ActorUserId_OccurredAtUtc",
            table: "AuditEvents",
            columns: new[] { "WorkspaceId", "ActorUserId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEvents_WorkspaceId_EventType_OccurredAtUtc",
            table: "AuditEvents",
            columns: new[] { "WorkspaceId", "EventType", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEvents_WorkspaceId_CorrelationId",
            table: "AuditEvents",
            columns: new[] { "WorkspaceId", "CorrelationId" });

        migrationBuilder.Sql("""
            CREATE FUNCTION toolmesh_prevent_audit_event_mutation() RETURNS trigger AS $$
            BEGIN
                RAISE EXCEPTION 'Audit events are append-only';
            END;
            $$ LANGUAGE plpgsql;

            CREATE TRIGGER "TR_AuditEvents_AppendOnly"
            BEFORE UPDATE OR DELETE ON "AuditEvents"
            FOR EACH ROW EXECUTE FUNCTION toolmesh_prevent_audit_event_mutation();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS \"TR_AuditEvents_AppendOnly\" ON \"AuditEvents\";");
        migrationBuilder.Sql("DROP FUNCTION IF EXISTS toolmesh_prevent_audit_event_mutation();");
        migrationBuilder.DropTable(name: "AuditEvents");
    }
}
