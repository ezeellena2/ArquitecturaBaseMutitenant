using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SystemRoleFormPersonDataPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // E16 (B2): el Dueño de cada organización existente recibe formpersondata.manage, como lo recibe al crearse (SystemRoles le
            // da Permissions.All); CompanyAdmin no. Una instalación que ya lo tenía no lo duplica. mt_owner respeta RLS forzada: cada
            // actualización entra a su alcance privado y avanza a mano la generación de los roles de la organización que cambia (cache.md §5).
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.Sql("""DO $upgrade$ DECLARE current_tenant_id uuid; DECLARE changed integer; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR current_tenant_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', current_tenant_id::text, true); UPDATE tenant."Roles" SET "Permissions" = array_append("Permissions", 'formpersondata.manage') WHERE "TenantId" = current_tenant_id AND "IsSystemRole" AND "Name" = 'TenantAdmin' AND "Scope" = 'Organization' AND "CompanyId" IS NULL AND NOT ('formpersondata.manage' = ANY("Permissions")); GET DIAGNOSTICS changed = ROW_COUNT; IF changed > 0 THEN INSERT INTO platform."CacheTagVersions" ("Tag", "Generation") VALUES ('t:' || replace(current_tenant_id::text, '-', '') || ':roles', 1) ON CONFLICT ("Tag") DO UPDATE SET "Generation" = platform."CacheTagVersions"."Generation" + 1; END IF; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $upgrade$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Upgrade aditivo: no hay procedencia por permiso para distinguir los ya existentes.
            // Down conserva los datos; retirar el módulo requiere su propia migración de normalización. La negativa a volver atrás
            // con datos de las personas guardados la da FormPersonData.Down, que corre después de este.
        }
    }
}
