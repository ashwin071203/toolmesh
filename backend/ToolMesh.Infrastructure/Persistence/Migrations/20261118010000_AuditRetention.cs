using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolMesh.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ToolMeshDbContext))]
[Migration("20261118010000_AuditRetention")]
public sealed class AuditRetention : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION toolmesh_prevent_audit_event_mutation() RETURNS trigger AS $$
            BEGIN
                IF current_setting('toolmesh.audit_retention', true) = 'on'
                   AND current_user = (
                       SELECT pg_get_userbyid(relowner)
                       FROM pg_class
                       WHERE oid = 'public."AuditEvents"'::regclass
                   ) THEN
                    RETURN OLD;
                END IF;
                RAISE EXCEPTION 'Audit events are append-only';
            END;
            $$ LANGUAGE plpgsql;

            CREATE OR REPLACE FUNCTION toolmesh_prune_audit_events(retention_days integer)
            RETURNS bigint
            LANGUAGE plpgsql
            SECURITY DEFINER
            SET search_path = pg_catalog, public
            AS $$
            DECLARE
                deleted_count bigint;
            BEGIN
                IF retention_days < 30 OR retention_days > 3650 THEN
                    RAISE EXCEPTION 'Audit retention must be between 30 and 3650 days';
                END IF;

                PERFORM set_config('toolmesh.audit_retention', 'on', true);
                WITH expired AS (
                    SELECT ctid
                    FROM public."AuditEvents"
                    WHERE "OccurredAtUtc" < CURRENT_TIMESTAMP - make_interval(days => retention_days)
                    ORDER BY "OccurredAtUtc"
                    LIMIT 5000
                    FOR UPDATE SKIP LOCKED
                )
                DELETE FROM public."AuditEvents" AS audit_event
                USING expired
                WHERE audit_event.ctid = expired.ctid;
                GET DIAGNOSTICS deleted_count = ROW_COUNT;
                RETURN deleted_count;
            END;
            $$;

            REVOKE ALL ON FUNCTION toolmesh_prune_audit_events(integer) FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION toolmesh_prune_audit_events(integer) TO CURRENT_USER;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP FUNCTION IF EXISTS toolmesh_prune_audit_events(integer);
            CREATE OR REPLACE FUNCTION toolmesh_prevent_audit_event_mutation() RETURNS trigger AS $$
            BEGIN
                RAISE EXCEPTION 'Audit events are append-only';
            END;
            $$ LANGUAGE plpgsql;
            """);
    }
}
