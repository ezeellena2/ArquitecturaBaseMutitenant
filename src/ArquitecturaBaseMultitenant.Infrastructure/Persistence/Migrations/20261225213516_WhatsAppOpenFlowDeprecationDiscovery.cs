using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Al arrancar una copia, las organizaciones con un retiro de Flows sin terminar, o con uno en uso que la versión anterior dejó con
    /// fecha para volver a mirarlo (trabajo 13). Devuelve solo ids, por páginas, y lee con la política <c>whatsapp_flow_deprecation_discovery</c>
    /// de <see cref="WhatsAppDueOrganizationDiscovery"/>. Es aditiva: la función <c>…with_due_flow_deprecations</c> la sigue usando la
    /// versión anterior mientras conviven, y se borra en el despliegue siguiente (ADR 0060).
    /// </summary>
    public partial class WhatsAppOpenFlowDeprecationDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_open_flow_deprecations(after_id uuid, page_size integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT b.\"TenantId\" FROM tenant.\"WhatsAppFlowBindings\" b WHERE (after_id IS NULL OR b.\"TenantId\" > after_id) AND (b.\"DeprecationState\" IN ('Pending', 'Uncertain') OR (b.\"DeprecationState\" IS NULL AND b.\"DeprecationNextCheckAtUtc\" IS NOT NULL)) ORDER BY b.\"TenantId\" LIMIT page_size $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_open_flow_deprecations(uuid, integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_open_flow_deprecations(uuid, integer) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_open_flow_deprecations(uuid, integer);");
        }
    }
}
