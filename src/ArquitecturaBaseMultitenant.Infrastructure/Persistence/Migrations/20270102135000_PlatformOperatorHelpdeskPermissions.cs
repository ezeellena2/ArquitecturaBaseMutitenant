using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>La bandeja de Soporte llega a quien ya administra operadores, salvo lo que se le quitó a propósito. Nadie cambia sus propios permisos.</summary>
    public partial class PlatformOperatorHelpdeskPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // La asignación decide quién puede delegar. El lock va en su propia sentencia: así la siguiente ya ve la edición y el
            // evento que se confirmaron mientras esperaba.
            migrationBuilder.Sql(
                """SELECT 1 FROM platform."PlatformPermissionAssignments" WHERE 'platform.operators.manage' = ANY("Permissions") """ +
                """ORDER BY "Id" FOR UPDATE;""");

            // Un permiso que alguien quitó no vuelve solo, tampoco al bajar y volver a subir. La gestión incluye la lectura: si la
            // lectura se quitó y sigue faltando, la gestión tampoco se da.
            // Se conservan el orden y los permisos previos, y se agregan juntos la asignación y su evento de auditoría.
            migrationBuilder.Sql(
                """WITH candidates AS (SELECT assignment."Id", ARRAY(""" +
                """SELECT permission.code FROM (VALUES ('platform.helpdesk.read', 1), ('platform.helpdesk.manage', 2)) AS permission(code, ordinal) """ +
                """WHERE NOT (permission.code = ANY(assignment."Permissions")) """ +
                """AND NOT EXISTS (SELECT FROM platform."SecurityEvents" ev WHERE ev."TargetAccountId" = assignment."UserId" """ +
                """AND ev."Type" = 'PlatformOperatorPermissionsChanged' """ +
                """AND (ev."Changes" -> permission.code ->> 'after' = 'false' """ +
                """OR (NOT ('platform.helpdesk.read' = ANY(assignment."Permissions")) """ +
                """AND ev."Changes" -> 'platform.helpdesk.read' ->> 'after' = 'false'))) ORDER BY permission.ordinal) AS missing """ +
                """FROM platform."PlatformPermissionAssignments" AS assignment WHERE 'platform.operators.manage' = ANY(assignment."Permissions") """ +
                """AND NOT (ARRAY['platform.helpdesk.read', 'platform.helpdesk.manage'] <@ assignment."Permissions") """ +
                """), """ +
                """changed AS (UPDATE platform."PlatformPermissionAssignments" AS assignment """ +
                """SET "Permissions" = assignment."Permissions" || candidates.missing FROM candidates """ +
                """WHERE assignment."Id" = candidates."Id" AND cardinality(candidates.missing) > 0 """ +
                """RETURNING assignment."UserId", candidates.missing) """ +
                """INSERT INTO platform."SecurityEvents" ("Id", "Type", "ActorKind", "ActorId", "TargetAccountId", "Reason", "OccurredAtUtc", "Changes") """ +
                """SELECT uuidv7(), 'PlatformOperatorPermissionsChanged', 'System', '00000000-0000-0000-0000-000000000000'::uuid, """ +
                """changed."UserId", 'Platform operator helpdesk permissions upgrade', CURRENT_TIMESTAMP, """ +
                """(SELECT jsonb_object_agg(permission, jsonb_build_object('before', false, 'after', true)) """ +
                """FROM unnest(changed.missing) AS permission) FROM changed;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Se conservan los permisos. Pueden haber sido delegados también por una persona.
        }
    }
}
