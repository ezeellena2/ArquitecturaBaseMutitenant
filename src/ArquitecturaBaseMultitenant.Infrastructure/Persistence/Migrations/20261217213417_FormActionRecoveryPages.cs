using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormActionRecoveryPages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Las firmas anteriores siguen disponibles durante el despliegue y la reversión.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_pending_form_actions( created_before_utc timestamp with time zone, now_utc timestamp with time zone, kinds smallint[], after_tenant uuid, max_tenants integer ) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM ( SELECT task."TenantId", task."Id", task."RecordId", task."Event", task."RuleId", task."Position", task."CreatedAtUtc", task."Kind" FROM tenant."FormActionExecutions" AS task WHERE task."State" = 'Pending' AND task."CreatedAtUtc" <= created_before_utc UNION ALL SELECT task."TenantId", task."Id", task."RecordId", task."Event", task."RuleId", task."Position", task."CreatedAtUtc", task."Kind" FROM tenant."FormActionExecutions" AS task WHERE task."StallNoticedAtUtc" IS NULL AND task."State" IN ('Failed','Uncertain') AND task."CreatedAtUtc" <= created_before_utc UNION ALL SELECT task."TenantId", task."Id", task."RecordId", task."Event", task."RuleId", task."Position", task."CreatedAtUtc", task."Kind" FROM tenant."FormActionRecipients" AS recipient JOIN tenant."FormActionExecutions" AS task ON task."TenantId" = recipient."TenantId" AND task."Id" = recipient."ExecutionId" WHERE (recipient."State" = 'Failed' OR (recipient."State" = 'Unconfirmed' AND recipient."FailureCode" IS DISTINCT FROM 'Reviewed')) AND task."State" = 'Done' AND task."StallNoticedAtUtc" IS NULL AND task."CreatedAtUtc" <= created_before_utc ) AS task JOIN tenant."FormRecords" AS record ON record."TenantId" = task."TenantId" AND record."Id" = task."RecordId" JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE organization."Kind" = 'Business' AND organization."Status" = 'Active' AND record."SupersededAtUtc" IS NULL AND record."VoidedAtUtc" IS NULL AND task."Kind" = ANY(kinds) AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND NOT EXISTS ( SELECT 1 FROM tenant."FormActionExecutions" AS previous WHERE previous."TenantId" = task."TenantId" AND previous."RecordId" = task."RecordId" AND previous."Event" = task."Event" AND previous."RuleId" = task."RuleId" AND previous."Position" < task."Position" AND previous."State" IN ('Pending', 'InProgress', 'Uncertain') ) AND task."TenantId" > after_tenant GROUP BY task."TenantId" ORDER BY task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_pending_form_actions(timestamp with time zone, timestamp with time zone, smallint[], uuid, integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_pending_form_actions(timestamp with time zone, timestamp with time zone, smallint[], uuid, integer) TO mt_app;");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_due_form_actions(due_before_utc timestamp with time zone, now_utc timestamp with time zone, after_tenant uuid, max_tenants integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM tenant."FormActionExecutions" AS task JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE task."NextAttemptAtUtc" <= due_before_utc AND organization."Kind" = 'Business' AND organization."Status" = 'Active' AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND task."TenantId" > after_tenant GROUP BY task."TenantId" ORDER BY task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_due_form_actions(timestamp with time zone, timestamp with time zone, uuid, integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_due_form_actions(timestamp with time zone, timestamp with time zone, uuid, integer) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_pending_form_actions(timestamp with time zone, timestamp with time zone, smallint[], uuid, integer);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_due_form_actions(timestamp with time zone, timestamp with time zone, uuid, integer);");
        }
    }
}
