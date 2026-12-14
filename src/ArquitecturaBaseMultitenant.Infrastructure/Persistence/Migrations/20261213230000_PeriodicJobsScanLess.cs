using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los trabajos periódicos recorren menos (KAN-702 y KAN-707). El rescate de archivos cuenta sus intentos y espera entre
    /// uno y otro; la función nueva convive con la anterior, que sigue usando la versión de antes. El descubrimiento de
    /// acciones de formularios parte de tres conjuntos chicos, cada uno con su índice, en vez de todas las terminadas.
    /// </summary>
    public partial class PeriodicJobsScanLess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "CleanupAttempts",
                schema: "tenant",
                table: "StoredFiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "CleanupDueAtUtc",
                schema: "tenant",
                table: "StoredFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CleanupAttempts",
                schema: "platform",
                table: "PlatformStoredFiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "CleanupDueAtUtc",
                schema: "platform",
                table: "PlatformStoredFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""CREATE FUNCTION platform.find_organizations_with_released_files(released_before_utc timestamp with time zone, due_at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT file."TenantId" FROM tenant."StoredFiles" file WHERE file."ReleasedAtUtc" < released_before_utc AND file."CleanupAttempts" < 10 AND (file."CleanupDueAtUtc" IS NULL OR file."CleanupDueAtUtc" <= due_at_utc) ORDER BY file."TenantId" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION platform.find_organizations_with_released_files(timestamp with time zone, timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION platform.find_organizations_with_released_files(timestamp with time zone, timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_pending_form_actions( created_before_utc timestamp with time zone, now_utc timestamp with time zone, kinds smallint[], max_tenants integer ) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM ( SELECT task."TenantId", task."Id", task."RecordId", task."Event", task."RuleId", task."Position", task."CreatedAtUtc", task."Kind" FROM tenant."FormActionExecutions" AS task WHERE task."State" = 'Pending' AND task."CreatedAtUtc" <= created_before_utc UNION ALL SELECT task."TenantId", task."Id", task."RecordId", task."Event", task."RuleId", task."Position", task."CreatedAtUtc", task."Kind" FROM tenant."FormActionExecutions" AS task WHERE task."StallNoticedAtUtc" IS NULL AND task."State" IN ('Failed','Uncertain') AND task."CreatedAtUtc" <= created_before_utc UNION ALL SELECT task."TenantId", task."Id", task."RecordId", task."Event", task."RuleId", task."Position", task."CreatedAtUtc", task."Kind" FROM tenant."FormActionRecipients" AS recipient JOIN tenant."FormActionExecutions" AS task ON task."TenantId" = recipient."TenantId" AND task."Id" = recipient."ExecutionId" WHERE (recipient."State" = 'Failed' OR (recipient."State" = 'Unconfirmed' AND recipient."FailureCode" IS DISTINCT FROM 'Reviewed')) AND task."State" = 'Done' AND task."StallNoticedAtUtc" IS NULL AND task."CreatedAtUtc" <= created_before_utc ) AS task JOIN tenant."FormRecords" AS record ON record."TenantId" = task."TenantId" AND record."Id" = task."RecordId" JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE organization."Kind" = 'Business' AND organization."Status" = 'Active' AND record."SupersededAtUtc" IS NULL AND record."VoidedAtUtc" IS NULL AND task."Kind" = ANY(kinds) AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND NOT EXISTS ( SELECT 1 FROM tenant."FormActionExecutions" AS previous WHERE previous."TenantId" = task."TenantId" AND previous."RecordId" = task."RecordId" AND previous."Event" = task."Event" AND previous."RuleId" = task."RuleId" AND previous."Position" < task."Position" AND previous."State" IN ('Pending', 'InProgress', 'Uncertain') ) GROUP BY task."TenantId" ORDER BY min(task."CreatedAtUtc"), task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_pending_form_actions( created_before_utc timestamp with time zone, now_utc timestamp with time zone, kinds smallint[], max_tenants integer ) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM tenant."FormActionExecutions" AS task JOIN tenant."FormRecords" AS record ON record."TenantId" = task."TenantId" AND record."Id" = task."RecordId" JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE organization."Kind" = 'Business' AND organization."Status" = 'Active' AND record."SupersededAtUtc" IS NULL AND record."VoidedAtUtc" IS NULL AND task."CreatedAtUtc" <= created_before_utc AND task."Kind" = ANY(kinds) AND (task."State" = 'Pending' OR (task."StallNoticedAtUtc" IS NULL AND (task."State" IN ('Failed','Uncertain') OR (task."State" = 'Done' AND EXISTS (SELECT 1 FROM tenant."FormActionRecipients" AS recipient WHERE recipient."TenantId" = task."TenantId" AND recipient."ExecutionId" = task."Id" AND (recipient."State" = 'Failed' OR (recipient."State" = 'Unconfirmed' AND recipient."FailureCode" IS DISTINCT FROM 'Reviewed'))))))) AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND NOT EXISTS ( SELECT 1 FROM tenant."FormActionExecutions" AS previous WHERE previous."TenantId" = task."TenantId" AND previous."RecordId" = task."RecordId" AND previous."Event" = task."Event" AND previous."RuleId" = task."RuleId" AND previous."Position" < task."Position" AND previous."State" IN ('Pending', 'InProgress', 'Uncertain') ) GROUP BY task."TenantId" ORDER BY min(task."CreatedAtUtc"), task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
            migrationBuilder.Sql("DROP FUNCTION platform.find_organizations_with_released_files(timestamp with time zone, timestamp with time zone);");

            migrationBuilder.DropColumn(
                name: "CleanupAttempts",
                schema: "tenant",
                table: "StoredFiles");

            migrationBuilder.DropColumn(
                name: "CleanupDueAtUtc",
                schema: "tenant",
                table: "StoredFiles");

            migrationBuilder.DropColumn(
                name: "CleanupAttempts",
                schema: "platform",
                table: "PlatformStoredFiles");

            migrationBuilder.DropColumn(
                name: "CleanupDueAtUtc",
                schema: "platform",
                table: "PlatformStoredFiles");
        }
    }
}
