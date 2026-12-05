using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SystemRoleFormRecordsExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // E15 (B2): el Dueño de cada organización existente recibe formrecords.export, como lo recibe al crearse (SystemRoles le da
            // Permissions.All); CompanyAdmin no. Una instalación que ya lo tenía no lo duplica. mt_owner respeta RLS forzada: cada
            // actualización entra a su alcance privado y avanza a mano la generación de los roles de la organización que cambia (cache.md §5).
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.Sql("""DO $upgrade$ DECLARE current_tenant_id uuid; DECLARE changed integer; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR current_tenant_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', current_tenant_id::text, true); UPDATE tenant."Roles" SET "Permissions" = array_append("Permissions", 'formrecords.export') WHERE "TenantId" = current_tenant_id AND "IsSystemRole" AND "Name" = 'TenantAdmin' AND "Scope" = 'Organization' AND "CompanyId" IS NULL AND NOT ('formrecords.export' = ANY("Permissions")); GET DIAGNOSTICS changed = ROW_COUNT; IF changed > 0 THEN INSERT INTO platform."CacheTagVersions" ("Tag", "Generation") VALUES ('t:' || replace(current_tenant_id::text, '-', '') || ':roles', 1) ON CONFLICT ("Tag") DO UPDATE SET "Generation" = platform."CacheTagVersions"."Generation" + 1; END IF; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $upgrade$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Upgrade aditivo: no hay procedencia por permiso para distinguir los ya existentes.
            // Down conserva los datos; retirar el módulo requiere su propia migración de normalización.

            // Volver atrás de la E15 se niega acá primero, antes que cualquier otro Down de respuestas, para no rehacer índices que
            // después no sirven. FormRecordsRead.Down repite la misma negativa al final, con las tablas tomadas y en la transacción que
            // suelta la columna Lane, que se lleva la clave del carril: FormWorkLeasesDropUserKey.Down y FormRecordsReadIndexes.Down no
            // la tocan, así que si entre las dos negativas entra una barrera Records, la segunda se niega con esa clave en su lugar y la
            // Api que sigue atendiendo conserva el árbitro de su ON CONFLICT.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDashboardSettings", tenant."FormWorkLeases" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDashboardSettings" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormWorkLeases" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDashboardSettings") THEN RAISE EXCEPTION 'Form dashboard settings cannot be represented by the previous schema.'; END IF; IF EXISTS (SELECT 1 FROM tenant."FormWorkLeases" WHERE "Lane" <> 'Catalogs' OR "Kind" = 'RecordExport') THEN RAISE EXCEPTION 'A record export work lease cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormWorkLeases" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormDashboardSettings" FORCE ROW LEVEL SECURITY;""");
        }
    }
}
