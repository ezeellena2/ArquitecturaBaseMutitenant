using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// La purga de las invitaciones que vencieron sin aceptarse (ADR 0062): el miembro guarda su contacto enmascarado, el vencimiento
    /// se descubre en cualquier estado de la organización y la retención descubre también las vencidas que ya están en la auditoría,
    /// menos la del Dueño pendiente de una organización sin cerrar. Las dos funciones conservan la firma y los permisos: la versión
    /// anterior registra con ellas los mismos vencimientos y, donde solo hay vencidas para purgar, no encuentra nada que borrar.
    /// </summary>
    public partial class InvitationExpiryRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<string>(
                name: "InvitedContact",
                schema: "tenant",
                table: "Members",
                type: "character varying(257)",
                maxLength: 257,
                nullable: true);

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_unrecorded_invitation_expiries(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT i."TenantId" FROM tenant."Invitations" i JOIN platform."Tenants" t ON t."Id" = i."TenantId" WHERE t."Kind" = 'Business' AND i."ExpiryRecordedAtUtc" IS NULL AND i."ExpiresAtUtc" <= at_utc AND (i."Status" = 'Pending' OR (i."Status" = 'Revoked' AND i."RevokedAtUtc" >= i."ExpiresAtUtc")) ORDER BY i."TenantId" $function$;""");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_expired_closed_invitations(closed_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT due.id FROM (SELECT closed."TenantId" AS id FROM tenant."Invitations" closed JOIN platform."Tenants" t ON t."Id" = closed."TenantId" WHERE t."Kind" = 'Business' AND closed."Status" <> 'Pending' AND closed."IssuedAtUtc" < closed_before_utc AND LEAST(COALESCE(closed."AcceptedAtUtc", closed."RevokedAtUtc", closed."ExpiresAtUtc"), closed."ExpiresAtUtc") < closed_before_utc AND NOT (closed."Status" = 'Revoked' AND closed."ExpiryRecordedAtUtc" IS NULL AND closed."RevokedAtUtc" IS NOT NULL AND closed."RevokedAtUtc" >= closed."ExpiresAtUtc") AND EXISTS (SELECT 1 FROM tenant."Invitations" newer WHERE newer."TenantId" = closed."TenantId" AND newer."MemberId" = closed."MemberId" AND newer."Destination" = closed."Destination" AND (newer."IssuedAtUtc", newer."Id") > (closed."IssuedAtUtc", closed."Id")) UNION SELECT expired."TenantId" AS id FROM tenant."Invitations" expired JOIN platform."Tenants" t ON t."Id" = expired."TenantId" WHERE t."Kind" = 'Business' AND expired."Status" = 'Pending' AND expired."ExpiryRecordedAtUtc" IS NOT NULL AND expired."ExpiresAtUtc" < closed_before_utc AND (t."Status" = 'Closed' OR NOT EXISTS (SELECT 1 FROM platform."PendingTenantOwners" pending WHERE pending."InvitationId" = expired."Id"))) AS due ORDER BY due.id $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // La versión anterior no tiene dónde guardarlo, y sin él la auditoría deja de nombrar a quien ya se purgó.
            // La migración corre como dueño sin organización: ve las filas solo dentro de la guarda y recupera FORCE RLS.
            migrationBuilder.Sql("""LOCK TABLE tenant."Members" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."Members" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."Members" WHERE "InvitedContact" IS NOT NULL) THEN RAISE EXCEPTION 'The contact kept by a purged invitation cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."Members" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_expired_closed_invitations(closed_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT closed."TenantId" FROM tenant."Invitations" closed JOIN platform."Tenants" t ON t."Id" = closed."TenantId" WHERE t."Kind" = 'Business' AND closed."Status" <> 'Pending' AND closed."IssuedAtUtc" < closed_before_utc AND LEAST(COALESCE(closed."AcceptedAtUtc", closed."RevokedAtUtc", closed."ExpiresAtUtc"), closed."ExpiresAtUtc") < closed_before_utc AND NOT (closed."Status" = 'Revoked' AND closed."ExpiryRecordedAtUtc" IS NULL AND closed."RevokedAtUtc" IS NOT NULL AND closed."RevokedAtUtc" >= closed."ExpiresAtUtc") AND EXISTS (SELECT 1 FROM tenant."Invitations" newer WHERE newer."TenantId" = closed."TenantId" AND newer."MemberId" = closed."MemberId" AND newer."Destination" = closed."Destination" AND (newer."IssuedAtUtc", newer."Id") > (closed."IssuedAtUtc", closed."Id")) ORDER BY closed."TenantId" $function$;""");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_organizations_with_unrecorded_invitation_expiries(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT i."TenantId" FROM tenant."Invitations" i JOIN platform."Tenants" t ON t."Id" = i."TenantId" WHERE t."Kind" = 'Business' AND t."Status" = 'Active' AND i."ExpiryRecordedAtUtc" IS NULL AND i."ExpiresAtUtc" <= at_utc AND (i."Status" = 'Pending' OR (i."Status" = 'Revoked' AND i."RevokedAtUtc" >= i."ExpiresAtUtc")) ORDER BY i."TenantId" $function$;""");

            migrationBuilder.DropColumn(
                name: "InvitedContact",
                schema: "tenant",
                table: "Members");
        }
    }
}
