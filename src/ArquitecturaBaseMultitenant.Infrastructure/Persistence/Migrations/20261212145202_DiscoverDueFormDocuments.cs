using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class DiscoverDueFormDocuments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_DueProposals";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_FormDocuments_DueProposals" ON tenant."FormDocuments" ("ExpiresAtUtc", "TenantId") WHERE "State" = 'Proposed' AND "ExpiresAtUtc" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_DueDiscards";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_FormDocuments_DueDiscards" ON tenant."FormDocuments" ("DeleteAtUtc", "TenantId") WHERE "State" IN ('Discarded', 'Unclassified') AND "RecordId" IS NULL AND "DeleteAtUtc" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<int>(name: "DiscardedExpiryDays", schema: "tenant", table: "FormDocuments", type: "integer", nullable: true);
        migrationBuilder.Sql("""CREATE POLICY form_document_retention_discovery ON tenant."FormDocuments" FOR SELECT TO mt_owner USING (true);""");
        migrationBuilder.Sql("""CREATE POLICY form_document_retention_discovery ON tenant."FormOrganizationSettings" FOR SELECT TO mt_owner USING (true);""");
        migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_due_form_documents(at_utc timestamp with time zone, default_expiry integer, default_discard integer, max_expiry integer, max_discard integer, min_expiry integer, min_discard integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH caps AS (SELECT COALESCE((SELECT ps."MaxProposedExpiryDays" FROM platform."FormPlatformSettings" ps LIMIT 1), max_expiry) AS expiry, COALESCE((SELECT ps."MaxDiscardedRetentionDays" FROM platform."FormPlatformSettings" ps LIMIT 1), max_discard) AS discard), potential AS (SELECT d."TenantId", d."ExpiresAtUtc" AS due_at, true AS expiry FROM tenant."FormDocuments" d WHERE d."State" = 'Proposed' AND d."ExpiresAtUtc" <= at_utc + pg_catalog.make_interval(days => default_expiry - min_expiry) UNION ALL SELECT d."TenantId", d."DeleteAtUtc", false FROM tenant."FormDocuments" d WHERE d."State" IN ('Discarded', 'Unclassified') AND d."RecordId" IS NULL AND d."DeleteAtUtc" <= at_utc + pg_catalog.make_interval(days => default_discard - min_discard)) SELECT due."TenantId" FROM potential due CROSS JOIN caps LEFT JOIN tenant."FormOrganizationSettings" os ON os."TenantId" = due."TenantId" WHERE (due.expiry AND due.due_at <= at_utc + pg_catalog.make_interval(days => default_expiry - LEAST(COALESCE(os."ProposedExpiryDays", default_expiry), caps.expiry))) OR (NOT due.expiry AND due.due_at <= at_utc + pg_catalog.make_interval(days => default_discard - LEAST(COALESCE(os."DiscardedRetentionDays", default_discard), caps.discard))) GROUP BY due."TenantId" ORDER BY min(due.due_at), due."TenantId" $function$;""");
        migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.list_organizations_with_due_form_documents(timestamp with time zone, integer, integer, integer, integer, integer, integer) FROM PUBLIC;""");
        migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_due_form_documents(timestamp with time zone, integer, integer, integer, integer, integer, integer) TO mt_app;""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_DueProposals";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_DueDiscards";""", suppressTransaction: true);
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_due_form_documents(timestamp with time zone, integer, integer, integer, integer, integer, integer);");
        migrationBuilder.Sql("""DROP POLICY form_document_retention_discovery ON tenant."FormOrganizationSettings";""");
        migrationBuilder.Sql("""DROP POLICY form_document_retention_discovery ON tenant."FormDocuments";""");
        migrationBuilder.DropColumn(name: "DiscardedExpiryDays", schema: "tenant", table: "FormDocuments");
    }
}
