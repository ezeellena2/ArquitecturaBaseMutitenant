using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormActionExecutionTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR 0080 (KAN-700): el turno por organización de las acciones de Formularios. La versión anterior no escribe estas
            // columnas (ADR 0060): Attempts toma 0 de la base y NextAttemptAtUtc, now() al crear la fila, así que lo que siga
            // creando vence ya y lo toma el turno. El default queda fuera del modelo: esta versión escribe siempre la columna
            // (nula si no le queda nada que hacer). Las filas que ya estaban quedan con la columna nula: las pendientes las
            // despierta el rescate, que busca por estado, sin recorrer la tabla acá con el bloqueo de las columnas nuevas tomado.
            // El índice parcial va aparte, con CONCURRENTLY, en FormActionExecutionDueIndexes.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                schema: "tenant",
                table: "FormActionExecutions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "FormActionExecutions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""ALTER TABLE tenant."FormActionExecutions" ALTER COLUMN "NextAttemptAtUtc" SET DEFAULT now();""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_due_form_actions(due_before_utc timestamp with time zone, now_utc timestamp with time zone, max_tenants integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT task."TenantId" FROM tenant."FormActionExecutions" AS task JOIN platform."Tenants" AS organization ON organization."Id" = task."TenantId" WHERE task."NextAttemptAtUtc" <= due_before_utc AND organization."Kind" = 'Business' AND organization."Status" = 'Active' AND EXISTS ( SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = task."TenantId" AND feature."FeatureKey" = 'forms' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc) ) GROUP BY task."TenantId" ORDER BY min(task."NextAttemptAtUtc"), task."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_due_form_actions(timestamp with time zone, timestamp with time zone, integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_due_form_actions(timestamp with time zone, timestamp with time zone, integer) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Una consulta en duda que espera su turno solo la retoma esta versión: volver atrás la dejaría «En curso» para
            // siempre. Se niega si hay alguna.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormActionExecutions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormActionExecutions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormActionExecutions" WHERE "State" = 'InProgress' AND "NextAttemptAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'FormActionExecutionTurns cannot be downgraded with a reconciliation waiting for its turn'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormActionExecutions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_due_form_actions(timestamp with time zone, timestamp with time zone, integer);");
            migrationBuilder.DropColumn(
                name: "Attempts",
                schema: "tenant",
                table: "FormActionExecutions");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "FormActionExecutions");
        }
    }
}
