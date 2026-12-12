using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>
/// La acción siguiente de una regla espera también a una anterior «En duda», como el motor (revisión de la E21): el
/// descubrimiento no despierta a una organización por una acción que todavía no puede correr.
/// </summary>
public partial class FormActionWaitsForUncertain : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_pending_form_actions( created_before_utc timestamp with time zone, now_utc timestamp with time zone, kinds smallint[], max_tenants integer ) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM tenant."FormActionExecutions" AS task JOIN tenant."FormRecords" AS record ON record."TenantId" = task."TenantId" AND record."Id" = task."RecordId" JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE organization."Kind" = 'Business' AND organization."Status" = 'Active' AND record."SupersededAtUtc" IS NULL AND record."VoidedAtUtc" IS NULL AND task."CreatedAtUtc" <= created_before_utc AND task."Kind" = ANY(kinds) AND (task."State" = 'Pending' OR (task."StallNoticedAtUtc" IS NULL AND (task."State" IN ('Failed','Uncertain') OR (task."State" = 'Done' AND EXISTS (SELECT 1 FROM tenant."FormActionRecipients" AS recipient WHERE recipient."TenantId" = task."TenantId" AND recipient."ExecutionId" = task."Id" AND (recipient."State" = 'Failed' OR (recipient."State" = 'Unconfirmed' AND recipient."FailureCode" IS DISTINCT FROM 'Reviewed'))))))) AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND NOT EXISTS ( SELECT 1 FROM tenant."FormActionExecutions" AS previous WHERE previous."TenantId" = task."TenantId" AND previous."RecordId" = task."RecordId" AND previous."Event" = task."Event" AND previous."RuleId" = task."RuleId" AND previous."Position" < task."Position" AND previous."State" IN ('Pending', 'InProgress', 'Uncertain') ) GROUP BY task."TenantId" ORDER BY min(task."CreatedAtUtc"), task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_pending_form_actions( created_before_utc timestamp with time zone, now_utc timestamp with time zone, kinds smallint[], max_tenants integer ) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM tenant."FormActionExecutions" AS task JOIN tenant."FormRecords" AS record ON record."TenantId" = task."TenantId" AND record."Id" = task."RecordId" JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE organization."Kind" = 'Business' AND organization."Status" = 'Active' AND record."SupersededAtUtc" IS NULL AND record."VoidedAtUtc" IS NULL AND task."CreatedAtUtc" <= created_before_utc AND task."Kind" = ANY(kinds) AND (task."State" = 'Pending' OR (task."StallNoticedAtUtc" IS NULL AND (task."State" IN ('Failed','Uncertain') OR (task."State" = 'Done' AND EXISTS (SELECT 1 FROM tenant."FormActionRecipients" AS recipient WHERE recipient."TenantId" = task."TenantId" AND recipient."ExecutionId" = task."Id" AND (recipient."State" = 'Failed' OR (recipient."State" = 'Unconfirmed' AND recipient."FailureCode" IS DISTINCT FROM 'Reviewed'))))))) AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) AND NOT EXISTS ( SELECT 1 FROM tenant."FormActionExecutions" AS previous WHERE previous."TenantId" = task."TenantId" AND previous."RecordId" = task."RecordId" AND previous."Event" = task."Event" AND previous."RuleId" = task."RuleId" AND previous."Position" < task."Position" AND previous."State" IN ('Pending', 'InProgress') ) GROUP BY task."TenantId" ORDER BY min(task."CreatedAtUtc"), task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
    }
}
