using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>La bandeja de Soporte llega a quien ya administra operadores. Nadie más puede darla y nadie cambia sus propios permisos.</summary>
    public partial class PlatformOperatorHelpdeskPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // La asignación decide quién puede delegar. Se toma el lock antes de calcular los faltantes para no superponer una edición.
            // Se conservan el orden y los permisos previos, y se agregan juntos la asignación y su evento de auditoría.
            migrationBuilder.Sql(
                """WITH candidates AS (SELECT assignment."Id", ARRAY(""" +
                """SELECT permission.code FROM (VALUES ('platform.helpdesk.read', 1), ('platform.helpdesk.manage', 2)) AS permission(code, ordinal) """ +
                """WHERE NOT (permission.code = ANY(assignment."Permissions")) ORDER BY permission.ordinal) AS missing """ +
                """FROM platform."PlatformPermissionAssignments" AS assignment WHERE 'platform.operators.manage' = ANY(assignment."Permissions") """ +
                """AND NOT (ARRAY['platform.helpdesk.read', 'platform.helpdesk.manage'] <@ assignment."Permissions") """ +
                """ORDER BY assignment."Id" FOR UPDATE), """ +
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
