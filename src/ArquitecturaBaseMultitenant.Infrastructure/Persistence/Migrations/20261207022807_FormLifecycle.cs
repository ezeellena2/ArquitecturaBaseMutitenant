using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El ciclo de vida de un formulario, E17 (§Datos de la spec): la baja en <c>FormDefinitionStates</c> (quién y cuándo, fuera del
    /// <c>xmin</c> del borrador, T7), el borrado lógico de <c>FormDefinitions</c> (el índice único del prefijo no se filtra, así queda
    /// reservado) y la deprecación de los Flows en <c>WhatsAppFlowBindings</c>. Su índice parcial para el worker va aparte, con
    /// <c>CONCURRENTLY</c>, en <c>FormLifecycleDeprecationIndex</c>. Excepción de ADR 0060: las columnas se agregan y se escriben en el
    /// mismo despliegue porque todavía no hay despliegue activo (la E10 va después del bloque, decisión 123) y volver a la imagen
    /// anterior no aplica. Por eso el <c>Down</c> se niega si hay un formulario dado de baja o borrado, o un Flow con su deprecación
    /// empezada: la imagen anterior lo mostraría activo o perdería lo que ya se pidió a Meta.
    /// </summary>
    public partial class FormLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeprecatedAtUtc",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeprecationFailureCount",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "DeprecationFence",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<bool>(
                name: "DeprecationInFlight",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeprecationLeaseExpiresAtUtc",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeprecationNextCheckAtUtc",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeprecationState",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeactivatedAtUtc",
                schema: "tenant",
                table: "FormDefinitionStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeactivatedByUserId",
                schema: "tenant",
                table: "FormDefinitionStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                schema: "tenant",
                table: "FormDefinitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeletedBy",
                schema: "tenant",
                table: "FormDefinitions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                schema: "tenant",
                table: "FormDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Se niega antes de cualquier DDL si se perdería una baja, un borrado o una deprecación empezada (guía de migración, paso 4).
            // Las tres tablas fuerzan la RLS también para su dueño, que corre la migración sin organización: la guarda mira entre NO FORCE
            // y FORCE, en la transacción de la migración, así que si se niega la RLS sigue forzada.
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", tenant."FormDefinitionStates", tenant."WhatsAppFlowBindings" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormDefinitionStates" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowBindings" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "IsDeleted") THEN RAISE EXCEPTION 'A deleted form cannot be represented by the previous schema.'; END IF; IF EXISTS (SELECT 1 FROM tenant."FormDefinitionStates" WHERE "DeactivatedAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'A deactivated form cannot be represented by the previous schema.'; END IF; IF EXISTS (SELECT 1 FROM tenant."WhatsAppFlowBindings" WHERE "DeprecationState" IS NOT NULL OR "DeprecationInFlight") THEN RAISE EXCEPTION 'A flow deprecation cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."WhatsAppFlowBindings" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormDefinitionStates" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "DeprecatedAtUtc",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeprecationFailureCount",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeprecationFence",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeprecationInFlight",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeprecationLeaseExpiresAtUtc",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeprecationNextCheckAtUtc",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeprecationState",
                schema: "tenant",
                table: "WhatsAppFlowBindings");

            migrationBuilder.DropColumn(
                name: "DeactivatedAtUtc",
                schema: "tenant",
                table: "FormDefinitionStates");

            migrationBuilder.DropColumn(
                name: "DeactivatedByUserId",
                schema: "tenant",
                table: "FormDefinitionStates");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                schema: "tenant",
                table: "FormDefinitions");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                schema: "tenant",
                table: "FormDefinitions");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                schema: "tenant",
                table: "FormDefinitions");
        }
    }
}
