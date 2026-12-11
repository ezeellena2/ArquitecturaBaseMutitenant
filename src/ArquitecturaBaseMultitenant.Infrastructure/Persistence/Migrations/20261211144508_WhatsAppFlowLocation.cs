using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppFlowLocation : Migration
    {
        private const string Discovery = """CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_flow_offers(at_utc timestamp with time zone, abandoned_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT s."TenantId" FROM tenant."WhatsAppFlowSessions" s JOIN platform."Tenants" t ON t."Id" = s."TenantId" WHERE t."Kind" = 'Business' AND """;
        private const string Expiry = """ AND s."State" <> 'Receiving' AND (s."State" <> 'Pending' OR (s."ExpiresAtUtc" <= at_utc AND (s."ResponseMessageId" IS NULL OR s."ExpiresAtUtc" <= abandoned_before_utc))) ORDER BY s."TenantId" $function$;""";
        private const string DropSingleValue = """ALTER TABLE tenant."FormRecordValues" DROP CONSTRAINT "CK_FormRecordValues_SingleValue";""";
        private const string AddSingleValue = """ALTER TABLE tenant."FormRecordValues" ADD CONSTRAINT "CK_FormRecordValues_SingleValue" CHECK (num_nonnulls("TextValue", "NumberValue", "DateValue", "BoolValue", "ChoiceId") = 1 AND ("NumberValue" IS NULL OR "NumberValue" <> 'NaN') AND (("ChoiceId" IS NOT NULL) = ("ChoiceLabel" IS NOT NULL)) AND ("ChoiceId" IS NOT NULL OR ("CatalogId" IS NULL AND "ChoiceCode" IS NULL AND "ChoiceDetail" IS NULL AND "ChoiceValue" IS NULL AND "ChoiceFields" IS NULL)) AND "Position" >= 0 AND """;
        private const string SingleValueWithLocation = """("Type" = 'MultiChoice' OR ("Type" <> 'Location' AND "Position" = 0) OR ("Type" = 'Location' AND "NumberValue" IS NOT NULL AND (("Position" = 0 AND "NumberValue" BETWEEN -90 AND 90) OR ("Position" = 1 AND "NumberValue" BETWEEN -180 AND 180) OR ("Position" = 2 AND "NumberValue" BETWEEN 0 AND 100000))))""";
        private const string SingleValueWithoutLocation = """("Type" = 'MultiChoice' OR "Position" = 0)""";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR 0060, decisión 123: se incorporan columnas y valores juntos antes de desplegar E20.
            // El prefijo entero se puede reintentar y la versión anterior conserva su índice.
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" ADD COLUMN IF NOT EXISTS "LocationState" character varying(60), ADD COLUMN IF NOT EXISTS "ProtectedLocation" text;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_ActivePayload";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_ActivePayload" ON tenant."WhatsAppFlowSessions" ("TenantId", "ExpiresAtUtc", "Id") WHERE "ProtectedOffer" IS NOT NULL OR "ProtectedLocation" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql(Discovery + """(s."ProtectedOffer" IS NOT NULL OR s."ProtectedLocation" IS NOT NULL)""" + Expiry);
            migrationBuilder.Sql(DropSingleValue);
            migrationBuilder.Sql(AddSingleValue + SingleValueWithLocation + ") NOT VALID;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", tenant."FormVersions", tenant."FormRecordValues", tenant."WhatsAppChatMessages", tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormVersions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecordValues" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "LocationState" IS NOT NULL OR "ProtectedLocation" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" WHERE "Kind" IN ('Location', 'LocationRequest')) OR EXISTS (SELECT 1 FROM tenant."FormRecordValues" WHERE "Type" = 'Location') OR EXISTS (SELECT 1 FROM tenant."FormVersions" WHERE "Questions" @> '[{"type":"Location"}]'::jsonb) OR EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "Draft" @> '{"questions":[{"type":"Location"}]}'::jsonb) THEN RAISE EXCEPTION 'WhatsAppFlowLocation cannot be reverted with locations'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormVersions" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecordValues" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql(DropSingleValue);
            migrationBuilder.Sql(AddSingleValue + SingleValueWithoutLocation + ") NOT VALID;");
            migrationBuilder.Sql(Discovery + """s."ProtectedOffer" IS NOT NULL""" + Expiry);
            // PostgreSQL retira el índice combinado al quitar su columna, bajo el lock de la guarda.
            migrationBuilder.DropColumn(
                name: "LocationState",
                schema: "tenant",
                table: "WhatsAppFlowSessions");

            migrationBuilder.DropColumn(
                name: "ProtectedLocation",
                schema: "tenant",
                table: "WhatsAppFlowSessions");
        }
    }
}
