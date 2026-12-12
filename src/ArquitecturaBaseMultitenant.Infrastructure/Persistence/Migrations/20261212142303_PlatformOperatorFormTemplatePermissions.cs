using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformOperatorFormTemplatePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Agrega el permiso una sola vez y conserva el orden de todas las asignaciones existentes.
            migrationBuilder.Sql("""WITH changed AS (UPDATE platform."PlatformPermissionAssignments" SET "Permissions" = array_append("Permissions", 'platform.formtemplates.manage') WHERE 'platform.operators.manage' = ANY("Permissions") AND NOT ('platform.formtemplates.manage' = ANY("Permissions")) RETURNING "UserId") INSERT INTO platform."SecurityEvents" ("Id", "Type", "ActorKind", "ActorId", "TargetAccountId", "Reason", "OccurredAtUtc", "Changes") SELECT uuidv7(), 'PlatformOperatorPermissionsChanged', 'System', '00000000-0000-0000-0000-000000000000'::uuid, changed."UserId", 'Platform operator form template permissions upgrade', CURRENT_TIMESTAMP, jsonb_build_object('platform.formtemplates.manage', jsonb_build_object('before', false, 'after', true)) FROM changed;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No se distingue el permiso agregado de uno previo o editado a mano. Se conserva junto con su evidencia.
        }
    }
}
