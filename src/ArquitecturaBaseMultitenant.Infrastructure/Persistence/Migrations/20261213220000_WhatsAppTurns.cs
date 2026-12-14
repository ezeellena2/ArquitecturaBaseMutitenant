using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0080 (KAN-705 y KAN-706): el turno por organización del bot, de las transcripciones y de las copias de avisos. Suma
    /// los intentos a los chats (la ráfaga pendiente) y a sus mensajes (el audio y el aviso pendientes), las funciones con las
    /// que el rescate descubre las organizaciones con algo vencido y la cola propia de las transcripciones
    /// (<c>whatsapptranscription</c>), para que el bot no espere detrás de una ráfaga de audios. Es aditiva (ADR 0060): la
    /// versión anterior no escribe las columnas nuevas y sus pendientes, con la columna nula, los atiende su propio sobre. Los
    /// índices parciales van aparte, con CONCURRENTLY, en <c>WhatsAppTurnIndexes</c>.
    /// </summary>
    public partial class WhatsAppTurns : Migration
    {
        private const string Messaging = "messaging";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                schema: "tenant",
                table: "WhatsAppChatMessages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "WhatsAppChatMessages",
                type: "timestamp with time zone",
                nullable: true);

            // El descubrimiento del rescate recorre todas las organizaciones (KAN-456): SECURITY DEFINER, como el de las descargas.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_assistant_bursts(due_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT chat."TenantId" FROM tenant."WhatsAppChats" AS chat WHERE chat."AssistantBurstMessageId" IS NOT NULL AND chat."TurnDueAtUtc" IS NOT NULL AND chat."NextAttemptAtUtc" <= due_before_utc ORDER BY chat."TenantId" $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_transcriptions(due_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT message."TenantId" FROM tenant."WhatsAppChatMessages" AS message WHERE message."MediaKind" = 'Audio' AND message."NextAttemptAtUtc" <= due_before_utc ORDER BY message."TenantId" $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_notice_copies(due_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT message."TenantId" FROM tenant."WhatsAppChatMessages" AS message WHERE message."FormActionNoticeId" IS NOT NULL AND message."NextAttemptAtUtc" <= due_before_utc ORDER BY message."TenantId" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_assistant_bursts(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_assistant_bursts(timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_transcriptions(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_transcriptions(timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_notice_copies(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_notice_copies(timestamp with time zone) TO mt_app;");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_whatsapptranscription",
                schema: Messaging,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_whatsapptranscription_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_whatsapptranscription_timestamp ON messaging.wolverine_queue_whatsapptranscription USING btree (timestamp);""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_whatsapptranscription_scheduled",
                schema: Messaging,
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    execution_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_whatsapptranscription_scheduled_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_whatsapptranscription_scheduled_execut_e654 ON messaging.wolverine_queue_whatsapptranscription_scheduled USING btree (execution_time);""");

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_queue_whatsapptranscription, messaging.wolverine_queue_whatsapptranscription_scheduled TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Volver atrás perdería turnos encolados o pendientes que la versión anterior no ve: se niega si hay alguno.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChats", tenant."WhatsAppChatMessages", messaging.wolverine_queue_whatsapptranscription, messaging.wolverine_queue_whatsapptranscription_scheduled IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChats" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppChats" WHERE "NextAttemptAtUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" WHERE "NextAttemptAtUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_whatsapptranscription) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_whatsapptranscription_scheduled) THEN RAISE EXCEPTION 'WhatsAppTurns cannot be downgraded with a pending WhatsApp turn item or envelope'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChats" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_assistant_bursts(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_transcriptions(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_notice_copies(timestamp with time zone);");

            migrationBuilder.DropTable(name: "wolverine_queue_whatsapptranscription_scheduled", schema: Messaging);
            migrationBuilder.DropTable(name: "wolverine_queue_whatsapptranscription", schema: Messaging);

            migrationBuilder.DropColumn(
                name: "Attempts",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "Attempts",
                schema: "tenant",
                table: "WhatsAppChatMessages");

            migrationBuilder.DropColumn(
                name: "NextAttemptAtUtc",
                schema: "tenant",
                table: "WhatsAppChatMessages");
        }
    }
}
