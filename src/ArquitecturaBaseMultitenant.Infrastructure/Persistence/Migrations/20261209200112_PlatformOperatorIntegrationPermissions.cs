using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformOperatorIntegrationPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // La asignación decide quién puede delegar. Se toma el lock antes de calcular los faltantes para no superponer una edición.
            // Se conservan el orden y los permisos previos, y se agregan juntos la asignación y su evento de auditoría.
            migrationBuilder.Sql(
                """WITH candidates AS (SELECT assignment."Id", ARRAY(""" +
                """SELECT permission.code FROM (VALUES ('platform.integrations.read', 1), ('platform.integrations.manage', 2)) AS permission(code, ordinal) """ +
                """WHERE NOT (permission.code = ANY(assignment."Permissions")) ORDER BY permission.ordinal) AS missing """ +
                """FROM platform."PlatformPermissionAssignments" AS assignment WHERE 'platform.operators.manage' = ANY(assignment."Permissions") """ +
                """AND NOT (ARRAY['platform.integrations.read', 'platform.integrations.manage'] <@ assignment."Permissions") """ +
                """ORDER BY assignment."Id" FOR UPDATE), """ +
                """changed AS (UPDATE platform."PlatformPermissionAssignments" AS assignment """ +
                """SET "Permissions" = assignment."Permissions" || candidates.missing FROM candidates """ +
                """WHERE assignment."Id" = candidates."Id" AND cardinality(candidates.missing) > 0 """ +
                """RETURNING assignment."UserId", candidates.missing) """ +
                """INSERT INTO platform."SecurityEvents" ("Id", "Type", "ActorKind", "ActorId", "TargetAccountId", "Reason", "OccurredAtUtc", "Changes") """ +
                """SELECT uuidv7(), 'PlatformOperatorPermissionsChanged', 'System', '00000000-0000-0000-0000-000000000000'::uuid, """ +
                """changed."UserId", 'Platform operator integration permissions upgrade', CURRENT_TIMESTAMP, """ +
                """(SELECT jsonb_object_agg(permission, jsonb_build_object('before', false, 'after', true)) """ +
                """FROM unnest(changed.missing) AS permission) FROM changed;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Upgrade aditivo. No se distingue un grant de la migración de un permiso otorgado por un operador.
            // Se conservan los permisos y la auditoría. El retiro físico del módulo tiene su propia normalización.
        }
    }
}
