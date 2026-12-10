using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppFlowSessionFiles : Migration
    {
        private const string Discovery = """CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_flow_offers(at_utc timestamp with time zone, abandoned_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT s."TenantId" FROM tenant."WhatsAppFlowSessions" s JOIN platform."Tenants" t ON t."Id" = s."TenantId" WHERE t."Kind" = 'Business' AND s."ProtectedOffer" IS NOT NULL""";
        private const string DiscoveryExpiry = """ AND (s."State" <> 'Pending' OR (s."ExpiresAtUtc" <= at_utc AND (s."ResponseMessageId" IS NULL OR s."ExpiresAtUtc" <= abandoned_before_utc))) ORDER BY s."TenantId" $function$;""";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_OpenBinding";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_OpenBinding" ON tenant."WhatsAppFlowSessions" ("TenantId", "BindingId") WHERE "State" IN ('Pending', 'Receiving');""", suppressTransaction: true);

            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // ADR 0060, decisión 123: E10 sale después del bloque. La versión anterior no puede leer Receiving.
            migrationBuilder.AddColumn<int>(
                name: "ExpectedFileCount",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                type: "integer",
                nullable: true);

            // CREATE OR REPLACE conserva el propietario y los permisos de la función de descubrimiento.
            migrationBuilder.Sql(Discovery + """ AND s."State" <> 'Receiving'""" + DiscoveryExpiry);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "State" = 'Receiving' OR "ExpectedFileCount" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppFlowSessionFiles cannot be reverted with an active file receipt'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");

            // El DROP queda detrás de la guarda, en su misma transacción. El bloqueo exclusivo ya se tomó.
            migrationBuilder.DropIndex(
                name: "IX_WhatsAppFlowSessions_OpenBinding",
                schema: "tenant",
                table: "WhatsAppFlowSessions");

            migrationBuilder.DropColumn(
                name: "ExpectedFileCount",
                schema: "tenant",
                table: "WhatsAppFlowSessions");

            migrationBuilder.Sql(Discovery + DiscoveryExpiry);
        }
    }
}
