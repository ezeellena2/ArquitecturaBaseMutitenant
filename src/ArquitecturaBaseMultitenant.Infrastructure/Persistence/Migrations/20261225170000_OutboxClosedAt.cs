using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Cuándo llegó cada envío a un estado final, y la función de la purga contando desde ahí (ADR 0062). Es aditiva: la versión
    /// anterior no escribe la columna, y lo que cierre ella, como lo que ya estaba cerrado, cuenta desde el envío o, sin envío, desde
    /// lo último entre el alta y el vencimiento, que es la fecha más prudente que queda. La firma de la función no cambia: mientras
    /// conviven, la anterior puede pedir un envío que todavía no cumplió el plazo, y la función lo conserva. Si es ella la que corre la
    /// purga, puede repetir ese mismo lote hasta gastar sus cinco minutos, sin perder datos. El <c>Down</c> pierde solo esa hora.
    /// </summary>
    public partial class OutboxClosedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAtUtc",
                schema: "platform",
                table: "OutboxMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION platform.purge_outbox_messages(ids uuid[], cutoff_utc timestamp with time zone) RETURNS integer LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH purged AS (DELETE FROM platform."OutboxMessages" AS o WHERE o."Id" = ANY(ids) AND (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL)) AND o."LeaseId" IS NULL AND COALESCE(o."ClosedAtUtc", o."SentAtUtc", GREATEST(o."CreatedAtUtc", o."DiscardAfterUtc")) < cutoff_utc AND NOT EXISTS (SELECT 1 FROM identity."LoginInvitations" AS li WHERE li."OutboxMessageId" = o."Id") AND NOT EXISTS (SELECT 1 FROM identity."AspNetUsers" AS u WHERE u."OperatorInvitationOutboxMessageId" = o."Id" AND u."Status" = 'Active' AND u."OperatorInvitationExpiresAtUtc" IS NOT NULL) RETURNING 1) SELECT count(*)::integer FROM purged $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION platform.purge_outbox_messages(ids uuid[], cutoff_utc timestamp with time zone) RETURNS integer LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH purged AS (DELETE FROM platform."OutboxMessages" AS o WHERE o."Id" = ANY(ids) AND (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL)) AND o."LeaseId" IS NULL AND COALESCE(o."SentAtUtc", o."CreatedAtUtc") < cutoff_utc AND NOT EXISTS (SELECT 1 FROM identity."LoginInvitations" AS li WHERE li."OutboxMessageId" = o."Id") AND NOT EXISTS (SELECT 1 FROM identity."AspNetUsers" AS u WHERE u."OperatorInvitationOutboxMessageId" = o."Id" AND u."Status" = 'Active' AND u."OperatorInvitationExpiresAtUtc" IS NOT NULL) RETURNING 1) SELECT count(*)::integer FROM purged $function$;""");

            migrationBuilder.DropColumn(
                name: "ClosedAtUtc",
                schema: "platform",
                table: "OutboxMessages");
        }
    }
}
