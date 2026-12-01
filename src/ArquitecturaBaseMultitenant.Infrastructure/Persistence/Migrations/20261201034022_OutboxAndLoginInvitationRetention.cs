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

            migrationBuilder.Sql("""DO $bootstrap$ DECLARE organization_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR organization_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', organization_id::text, true); UPDATE identity."LoginInvitations" target SET "OutboxMessageId" = source."OutboxMessageId" FROM tenant."Invitations" source WHERE target."TenantId" = organization_id AND source."TenantId" = organization_id AND source."Id" = target."InvitationId" AND source."Status" = 'Pending' AND source."OutboxMessageId" IS NOT NULL; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $bootstrap$;""");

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
