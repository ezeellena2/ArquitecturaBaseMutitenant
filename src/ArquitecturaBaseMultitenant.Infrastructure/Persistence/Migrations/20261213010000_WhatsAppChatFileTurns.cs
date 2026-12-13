using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppChatFileTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR 0080 (KAN-669): el turno por organización de las descargas. La versión anterior no escribe estas columnas
            // (ADR 0060): Attempts toma 0 de la base y NextAttemptAtUtc, now() al llegar el archivo, así que todo pendiente
            // tiene próxima vez y el reclamo y el rescate filtran y ordenan por la columna, que es lo que ve el índice parcial.
            // El default queda fuera del modelo: esta versión escribe siempre la columna (null en un vínculo terminado). Los
            // pendientes que ya estaban vencen desde que llegaron. Los índices parciales van aparte, con CONCURRENTLY, en
            // WhatsAppChatFileDueIndexes.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                schema: "tenant",
                table: "WhatsAppChatFiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "WhatsAppChatFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAtUtc",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatFiles" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""UPDATE tenant."WhatsAppChatFiles" SET "NextAttemptAtUtc" = "CreatedAtUtc" WHERE "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatFiles" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""UPDATE platform."PlatformWhatsAppChatFiles" SET "NextAttemptAtUtc" = "CreatedAtUtc" WHERE "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatFiles" ALTER COLUMN "NextAttemptAtUtc" SET DEFAULT now();""");
            migrationBuilder.Sql("""ALTER TABLE platform."PlatformWhatsAppChatFiles" ALTER COLUMN "NextAttemptAtUtc" SET DEFAULT now();""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_chat_media(due_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT file."TenantId" FROM tenant."WhatsAppChatFiles" AS file WHERE file."State" IN ('Pending', 'Retrying') AND file."NextAttemptAtUtc" <= due_before_utc ORDER BY file."TenantId" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_chat_media(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_chat_media(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Volver atrás perdería los intentos anotados de las descargas pendientes: se niega si hay alguno.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChatFiles", platform."PlatformWhatsAppChatFiles" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatFiles" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppChatFiles" WHERE "Attempts" > 0) OR EXISTS (SELECT 1 FROM platform."PlatformWhatsAppChatFiles" WHERE "Attempts" > 0) THEN RAISE EXCEPTION 'WhatsAppChatFileTurns cannot be downgraded with a recorded download attempt'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatFiles" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_chat_media(timestamp with time zone);");
            migrationBuilder.DropColumn(
                name: "Attempts",
                schema: "tenant",
                table: "WhatsAppChatFiles");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "WhatsAppChatFiles");

            migrationBuilder.DropColumn(
                name: "Attempts",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles");
        }
    }
}
