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

            migrationBuilder.Sql("""GRANT DELETE ON TABLE platform."OutboxMessages" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql("""REVOKE DELETE ON TABLE platform."OutboxMessages" FROM mt_app;""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION identity.sync_login_invitation() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $function$ BEGIN IF TG_OP = 'DELETE' OR NEW."Status" <> 'Pending' THEN DELETE FROM identity."LoginInvitations" WHERE "TenantId" = OLD."TenantId" AND "InvitationId" = OLD."Id"; RETURN NULL; END IF; INSERT INTO identity."LoginInvitations" ("TenantId", "InvitationId", "MemberId", "Destination", "IssuedAtUtc", "ExpiresAtUtc") VALUES (NEW."TenantId", NEW."Id", NEW."MemberId", NEW."Destination", NEW."IssuedAtUtc", NEW."ExpiresAtUtc") ON CONFLICT ("TenantId", "InvitationId") DO UPDATE SET "MemberId" = EXCLUDED."MemberId", "Destination" = EXCLUDED."Destination", "IssuedAtUtc" = EXCLUDED."IssuedAtUtc", "ExpiresAtUtc" = EXCLUDED."ExpiresAtUtc"; RETURN NULL; END $function$;""");

            migrationBuilder.DropColumn(
                name: "OutboxMessageId",
                schema: "identity",
                table: "LoginInvitations");
        }
    }
}
