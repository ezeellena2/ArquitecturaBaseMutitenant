using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>Descubrimiento acotado de acciones despertables para la red común (ADR 0076).</summary>
public partial class FormActionWakeupDiscovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionExecutions_StalledNoticeReady";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionExecutions_StalledNoticeReady" ON tenant."FormActionExecutions" ("CreatedAtUtc", "TenantId", "Kind") WHERE "State" IN ('Failed', 'Uncertain') AND "StallNoticedAtUtc" IS NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""CREATE POLICY form_action_wakeup_discovery ON tenant."FormActionExecutions" FOR SELECT TO mt_owner USING (true); CREATE POLICY form_action_wakeup_discovery ON tenant."FormRecords" FOR SELECT TO mt_owner USING (true); CREATE FUNCTION tenant.list_organizations_with_pending_form_actions( created_before_utc timestamp with time zone, now_utc timestamp with time zone, kinds smallint[], max_tenants integer ) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM tenant."FormActionExecutions" AS task JOIN tenant."FormRecords" AS record ON record."TenantId" = task."TenantId" AND record."Id" = task."RecordId" JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE organization."Kind" = 'Business' AND organization."Status" = 'Active' AND record."SupersededAtUtc" IS NULL AND record."VoidedAtUtc" IS NULL AND task."CreatedAtUtc" <= created_before_utc AND task."Kind" = ANY(kinds) AND (task."State" = 'Pending' OR (task."State" IN ('Failed', 'Uncertain') AND task."StallNoticedAtUtc" IS NULL)) AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND NOT EXISTS ( SELECT 1 FROM tenant."FormActionExecutions" AS previous WHERE previous."TenantId" = task."TenantId" AND previous."RecordId" = task."RecordId" AND previous."Event" = task."Event" AND previous."RuleId" = task."RuleId" AND previous."Position" < task."Position" AND previous."State" IN ('Pending', 'InProgress') ) GROUP BY task."TenantId" ORDER BY min(task."CreatedAtUtc"), task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$; REVOKE ALL ON FUNCTION tenant.list_organizations_with_pending_form_actions( timestamp with time zone, timestamp with time zone, smallint[], integer) FROM PUBLIC; GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_pending_form_actions( timestamp with time zone, timestamp with time zone, smallint[], integer) TO mt_app;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""SELECT tenant.assert_form_workflow_can_roll_back();""");
        migrationBuilder.DropIndex(name: "IX_FormActionExecutions_StalledNoticeReady", table: "FormActionExecutions", schema: "tenant");
        migrationBuilder.Sql("""DROP FUNCTION tenant.list_organizations_with_pending_form_actions( timestamp with time zone, timestamp with time zone, smallint[], integer); DROP POLICY form_action_wakeup_discovery ON tenant."FormRecords"; DROP POLICY form_action_wakeup_discovery ON tenant."FormActionExecutions";""");
    }
}
