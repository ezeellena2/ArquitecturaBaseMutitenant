using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// En qué organizaciones dejó algo una cuenta sin ser miembro, para que su baja entre también ahí (ADR 0035): una función
    /// <c>SECURITY DEFINER</c> por módulo, por cuenta y con <c>search_path = pg_catalog</c>. La política es <c>USING (true)</c>
    /// porque otra condición se evaluaría antes que <c>@&gt;</c>, que no es a prueba de fugas, y dejaría sin uso el índice GIN de
    /// <c>AssistantDurableOperations</c>. Puramente aditiva: la versión anterior no las llama (ADR 0060).
    /// </summary>
    public partial class AccountDeletionDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("CREATE POLICY account_deletion_discovery ON tenant.\"FormRecords\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY account_deletion_discovery ON tenant.\"WhatsAppChatMessages\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY account_deletion_discovery ON tenant.\"WhatsAppFlowSessions\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY account_deletion_discovery ON tenant.\"AssistantDurableOperations\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_form_organizations_with_account_locations(account_id uuid) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT r.\"TenantId\" FROM tenant.\"FormRecords\" r WHERE r.\"LocationAccountId\" = account_id $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_form_organizations_with_account_locations(uuid) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_form_organizations_with_account_locations(uuid) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_account_locations(account_id uuid) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT m.\"TenantId\" FROM tenant.\"WhatsAppChatMessages\" m WHERE m.\"LocationAccountId\" = account_id UNION SELECT s.\"TenantId\" FROM tenant.\"WhatsAppFlowSessions\" s WHERE s.\"LocationAccountId\" = account_id $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_account_locations(uuid) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_account_locations(uuid) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_assistant_tenants_citing_account(account_id uuid) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT o.\"TenantId\" FROM tenant.\"AssistantDurableOperations\" o WHERE o.\"SubjectUserIds\" @> ARRAY[account_id]::uuid[] $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_assistant_tenants_citing_account(uuid) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_assistant_tenants_citing_account(uuid) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_assistant_tenants_citing_account(uuid);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_account_locations(uuid);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_form_organizations_with_account_locations(uuid);");
            migrationBuilder.Sql("DROP POLICY account_deletion_discovery ON tenant.\"AssistantDurableOperations\";");
            migrationBuilder.Sql("DROP POLICY account_deletion_discovery ON tenant.\"WhatsAppFlowSessions\";");
            migrationBuilder.Sql("DROP POLICY account_deletion_discovery ON tenant.\"WhatsAppChatMessages\";");
            migrationBuilder.Sql("DROP POLICY account_deletion_discovery ON tenant.\"FormRecords\";");
        }
    }
}
