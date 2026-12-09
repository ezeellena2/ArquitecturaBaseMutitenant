using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Puebla las proyecciones después de confirmar el DDL. La RLS se mantiene forzada.</summary>
    public partial class FormCatalogReferencesBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Se cuenta después de tomar la fila del catálogo: un delta pendiente espera y se suma después.
            migrationBuilder.Sql("""DO $backfill$ DECLARE organization_id uuid; DECLARE form_id uuid; DECLARE catalog_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN""" +
                """ FOR organization_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' ORDER BY "Id" LOOP""" +
                """ PERFORM set_config('app.tenant_id', organization_id::text, true);""" +
                """ FOR form_id IN SELECT "Id" FROM tenant."FormDefinitions" WHERE "TenantId" = organization_id AND NOT "IsDeleted" ORDER BY "Id" LOOP""" +
                """ PERFORM tenant.refresh_form_catalog_references(organization_id, form_id); END LOOP;""" +
                """ FOR catalog_id IN SELECT "Id" FROM tenant."FormCatalogs" WHERE "TenantId" = organization_id ORDER BY "Id" LOOP""" +
                """ PERFORM 1 FROM tenant."FormCatalogs" WHERE "TenantId" = organization_id AND "Id" = catalog_id FOR NO KEY UPDATE;""" +
                """ IF FOUND THEN WITH items AS MATERIALIZED (SELECT "IsActive", "FieldValuesJson" FROM tenant."FormCatalogItems" WHERE "TenantId" = organization_id AND "CatalogId" = catalog_id),""" +
                """ counts AS (SELECT count(*)::int AS total, count(*) FILTER (WHERE "IsActive")::int AS active FROM items),""" +
                """ fields AS (SELECT field.key, count(*)::int AS quantity FROM items""" +
                """ CROSS JOIN LATERAL jsonb_each_text(CASE WHEN jsonb_typeof(items."FieldValuesJson") = 'object' THEN items."FieldValuesJson" ELSE '{}'::jsonb END) AS field(key, value) WHERE field.value <> '' GROUP BY field.key)""" +
                """ UPDATE tenant."FormCatalogs" SET "OptionCount" = counts.total, "ActiveOptionCount" = counts.active,""" +
                """ "FieldOptionCounts" = COALESCE((SELECT jsonb_object_agg(fields.key, fields.quantity) FROM fields), '{}'::jsonb)""" +
                """ FROM counts WHERE "TenantId" = organization_id AND "Id" = catalog_id; END IF; END LOOP; END LOOP;""" +
                """ PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END; $backfill$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Las proyecciones siguen siendo válidas. El Down anterior las retira junto con sus triggers.
        }
    }
}
