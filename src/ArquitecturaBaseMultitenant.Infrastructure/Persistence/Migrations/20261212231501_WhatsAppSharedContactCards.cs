using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class WhatsAppSharedContactCards : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<byte[]>(
            name: "SharedContactData",
            schema: "tenant",
            table: "WhatsAppChatMessages",
            type: "bytea",
            nullable: true);
        migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_expired_shared_contacts(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS ( SELECT COALESCE((SELECT settings."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" AS settings LIMIT 1), 3650) AS max_days ) SELECT org."Id" FROM platform."Tenants" AS org CROSS JOIN platform_limit LEFT JOIN tenant."WhatsAppOrganizationSettings" AS settings ON settings."TenantId" = org."Id" WHERE org."Kind" = 'Business' AND EXISTS ( SELECT 1 FROM tenant."WhatsAppChatMessages" AS message WHERE message."TenantId" = org."Id" AND message."SharedContactData" IS NOT NULL AND message."CreatedAtUtc" <= at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(settings."ChatRetentionDays", 90), platform_limit.max_days))) ORDER BY org."Id" $function$;""");
        migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_expired_shared_contacts(timestamp with time zone) FROM PUBLIC;");
        migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_expired_shared_contacts(timestamp with time zone) TO mt_app;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChatMessages" IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" WHERE "SharedContactData" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppSharedContactCards cannot be downgraded with retained contacts'; END IF; END $$;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_expired_shared_contacts(timestamp with time zone);");
        migrationBuilder.DropColumn(name: "SharedContactData", schema: "tenant", table: "WhatsAppChatMessages");
    }
}
