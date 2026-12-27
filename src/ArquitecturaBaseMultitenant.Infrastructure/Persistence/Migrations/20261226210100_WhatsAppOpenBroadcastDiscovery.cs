using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Las organizaciones con alguna difusión sin terminar, sea para cuando sea, o con algo de una terminada en la cola: las que retoma una copia al
    /// arrancar (trabajo 12). No mira el módulo ni el estado de la organización, que se comprueban al atender cada aviso. Las dos funciones
    /// que recorrían las difusiones por reloj quedan para la versión anterior, que convive (ADR 0060). Usa las políticas
    /// <c>whatsapp_broadcast_discovery</c>, que ya están.
    /// </summary>
    public partial class WhatsAppOpenBroadcastDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_open_broadcasts(after_id uuid, page_size integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT b."TenantId" FROM tenant."WhatsAppBroadcasts" b WHERE (after_id IS NULL OR b."TenantId" > after_id) AND (b."Status" IN ('Scheduled', 'Sending') OR b."Status" = 'Paused' AND b."PausedReason" IS DISTINCT FROM 'WindowExpired' OR b."Status" IN ('Paused', 'Cancelled') AND EXISTS (SELECT 1 FROM tenant."WhatsAppBroadcastRecipients" r WHERE r."TenantId" = b."TenantId" AND r."BroadcastId" = b."Id" AND r."Status" = 'Queued')) ORDER BY b."TenantId" LIMIT page_size $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_open_broadcasts(uuid, integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_open_broadcasts(uuid, integer) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_open_broadcasts(uuid, integer);");
        }
    }
}
