using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// La búsqueda del arranque de las difusiones (trabajo 12), escrita en tres: lo que está en curso, lo que está en pausa y lo terminado que dejó
    /// algo en la cola. Con las tres condiciones en un solo «o», PostgreSQL leía las difusiones de todas las organizaciones, también las que ya
    /// salieron. Así cada una entra por el índice del estado. Devuelve lo mismo, con la firma y los permisos de antes.
    /// </summary>
    public partial class WhatsAppOpenBroadcastDiscoveryByStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_open_broadcasts(after_id uuid, page_size integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT b."TenantId" FROM tenant."WhatsAppBroadcasts" b WHERE (after_id IS NULL OR b."TenantId" > after_id) AND b."Status" IN ('Scheduled', 'Sending') UNION SELECT b."TenantId" FROM tenant."WhatsAppBroadcasts" b WHERE (after_id IS NULL OR b."TenantId" > after_id) AND b."Status" = 'Paused' AND b."PausedReason" IS DISTINCT FROM 'WindowExpired' UNION SELECT b."TenantId" FROM tenant."WhatsAppBroadcasts" b WHERE (after_id IS NULL OR b."TenantId" > after_id) AND b."Status" IN ('Paused', 'Cancelled') AND EXISTS (SELECT 1 FROM tenant."WhatsAppBroadcastRecipients" r WHERE r."TenantId" = b."TenantId" AND r."BroadcastId" = b."Id" AND r."Status" = 'Queued') ORDER BY "TenantId" LIMIT page_size $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_open_broadcasts(after_id uuid, page_size integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT b."TenantId" FROM tenant."WhatsAppBroadcasts" b WHERE (after_id IS NULL OR b."TenantId" > after_id) AND (b."Status" IN ('Scheduled', 'Sending') OR b."Status" = 'Paused' AND b."PausedReason" IS DISTINCT FROM 'WindowExpired' OR b."Status" IN ('Paused', 'Cancelled') AND EXISTS (SELECT 1 FROM tenant."WhatsAppBroadcastRecipients" r WHERE r."TenantId" = b."TenantId" AND r."BroadcastId" = b."Id" AND r."Status" = 'Queued')) ORDER BY b."TenantId" LIMIT page_size $function$;""");
        }
    }
}
