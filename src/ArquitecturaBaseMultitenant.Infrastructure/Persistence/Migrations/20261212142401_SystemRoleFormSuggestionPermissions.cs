using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class SystemRoleFormSuggestionPermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        // Excepción E23 de la ADR 0060: el catálogo y el permiso se publican en el mismo corte anterior al primer despliegue.
        // El dueño de la base también está sujeto a RLS. La generación cambia en la misma transacción que el permiso.
        migrationBuilder.Sql("""DO $upgrade$ DECLARE tenant_id uuid; changed integer; previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR tenant_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', tenant_id::text, true); UPDATE tenant."Roles" AS r SET "Permissions" = array_append(r."Permissions", 'formsuggestions.manage') WHERE r."TenantId" = tenant_id AND r."IsSystemRole" AND r."Name" = 'TenantAdmin' AND r."Scope" = 'Organization' AND r."CompanyId" IS NULL AND NOT ('formsuggestions.manage' = ANY(r."Permissions")); GET DIAGNOSTICS changed = ROW_COUNT; IF changed > 0 THEN INSERT INTO platform."CacheTagVersions" ("Tag", "Generation") VALUES ('t:' || replace(tenant_id::text, '-', '') || ':roles', 1) ON CONFLICT ("Tag") DO UPDATE SET "Generation" = platform."CacheTagVersions"."Generation" + 1; END IF; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $upgrade$;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Aditiva como los otros permisos de Forms: no revoca un permiso que ya pudiera haberse delegado.
    }
}
