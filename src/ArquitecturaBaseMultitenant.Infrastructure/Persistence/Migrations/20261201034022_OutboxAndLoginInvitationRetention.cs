using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OutboxAndLoginInvitationRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<Guid>(
                name: "OutboxMessageId",
                schema: "identity",
                table: "LoginInvitations",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION identity.sync_login_invitation() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $function$ BEGIN IF TG_OP = 'DELETE' OR NEW."Status" <> 'Pending' THEN DELETE FROM identity."LoginInvitations" WHERE "TenantId" = OLD."TenantId" AND "InvitationId" = OLD."Id"; RETURN NULL; END IF; INSERT INTO identity."LoginInvitations" ("TenantId", "InvitationId", "MemberId", "Destination", "IssuedAtUtc", "ExpiresAtUtc", "OutboxMessageId") VALUES (NEW."TenantId", NEW."Id", NEW."MemberId", NEW."Destination", NEW."IssuedAtUtc", NEW."ExpiresAtUtc", NEW."OutboxMessageId") ON CONFLICT ("TenantId", "InvitationId") DO UPDATE SET "MemberId" = EXCLUDED."MemberId", "Destination" = EXCLUDED."Destination", "IssuedAtUtc" = EXCLUDED."IssuedAtUtc", "ExpiresAtUtc" = EXCLUDED."ExpiresAtUtc", "OutboxMessageId" = EXCLUDED."OutboxMessageId"; RETURN NULL; END $function$;""");

            // El backfill de las invitaciones que ya estaban va en LoginInvitationOutboxBackfill: acá el ADD COLUMN retiene
            // ACCESS EXCLUSIVE hasta el commit, y recorrer las organizaciones con ese bloqueo frenaba toda lectura de la tabla.

            // mt_app no borra la cola directo: solo con esta función, que vuelve a pedir lo mismo que la retención (terminada, sin
            // lease, vencida y sin una invitación pendiente que la use) aunque le pasen otros ids.
            migrationBuilder.Sql("""CREATE FUNCTION platform.purge_outbox_messages(ids uuid[], cutoff_utc timestamp with time zone) RETURNS integer LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH purged AS (DELETE FROM platform."OutboxMessages" AS o WHERE o."Id" = ANY(ids) AND (o."Status" IN ('Sent', 'Cancelled', 'Uncertain') OR (o."Status" = 'Failed' AND o."NextAttemptAtUtc" IS NULL)) AND o."LeaseId" IS NULL AND COALESCE(o."SentAtUtc", o."CreatedAtUtc") < cutoff_utc AND NOT EXISTS (SELECT 1 FROM identity."LoginInvitations" AS li WHERE li."OutboxMessageId" = o."Id") AND NOT EXISTS (SELECT 1 FROM identity."AspNetUsers" AS u WHERE u."OperatorInvitationOutboxMessageId" = o."Id" AND u."Status" = 'Active' AND u."OperatorInvitationExpiresAtUtc" IS NOT NULL) RETURNING 1) SELECT count(*)::integer FROM purged $function$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION platform.purge_outbox_messages(uuid[], timestamp with time zone) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION platform.purge_outbox_messages(uuid[], timestamp with time zone) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql("""DROP FUNCTION platform.purge_outbox_messages(uuid[], timestamp with time zone);""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION identity.sync_login_invitation() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $function$ BEGIN IF TG_OP = 'DELETE' OR NEW."Status" <> 'Pending' THEN DELETE FROM identity."LoginInvitations" WHERE "TenantId" = OLD."TenantId" AND "InvitationId" = OLD."Id"; RETURN NULL; END IF; INSERT INTO identity."LoginInvitations" ("TenantId", "InvitationId", "MemberId", "Destination", "IssuedAtUtc", "ExpiresAtUtc") VALUES (NEW."TenantId", NEW."Id", NEW."MemberId", NEW."Destination", NEW."IssuedAtUtc", NEW."ExpiresAtUtc") ON CONFLICT ("TenantId", "InvitationId") DO UPDATE SET "MemberId" = EXCLUDED."MemberId", "Destination" = EXCLUDED."Destination", "IssuedAtUtc" = EXCLUDED."IssuedAtUtc", "ExpiresAtUtc" = EXCLUDED."ExpiresAtUtc"; RETURN NULL; END $function$;""");

            migrationBuilder.DropColumn(
                name: "OutboxMessageId",
                schema: "identity",
                table: "LoginInvitations");
        }
    }
}
