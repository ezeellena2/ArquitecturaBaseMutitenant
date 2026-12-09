using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Puebla el detalle de catálogos después de confirmar los cambios de esquema.</summary>
    public partial class FormCatalogDetailBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""DO $backfill$ DECLARE organization_id uuid; DECLARE form_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN""" +
                """ FOR organization_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' ORDER BY "Id" LOOP""" +
                """ PERFORM set_config('app.tenant_id', organization_id::text, true);""" +
                """ FOR form_id IN SELECT DISTINCT "FormId" FROM tenant."FormCatalogReferences" WHERE "TenantId" = organization_id ORDER BY "FormId" LOOP""" +
                """ PERFORM tenant.refresh_form_catalog_references(organization_id, form_id); END LOOP;""" +
                """ UPDATE tenant."FormCatalogs" SET "MemberFilterRoleIds" = tenant.form_catalog_member_filter_ids("Filters", 'role'),""" +
                """ "MemberFilterCompanyIds" = tenant.form_catalog_member_filter_ids("Filters", 'company')""" +
                """ WHERE "TenantId" = organization_id AND "Source" = 'Members'; END LOOP;""" +
                """ PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END; $backfill$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Las fuentes siguen completas. El Down anterior retira las proyecciones.
        }
    }
}
