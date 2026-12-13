using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class FormDocumentStateOrder : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ApplySort ordena el enum con este CASE y conserva ReceivedAtUtc DESC, Id ASC en ambos sentidos.
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_StateOrderAsc_ReceivedAt_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDocuments_StateOrderAsc_ReceivedAt_Id" ON tenant."FormDocuments" ("TenantId", (CASE WHEN "State" = 'Received' THEN 0 WHEN "State" = 'Proposed' THEN 1 WHEN "State" = 'Unclassified' THEN 2 WHEN "State" = 'Confirmed' THEN 3 WHEN "State" = 'AutoLoaded' THEN 4 WHEN "State" = 'Discarded' THEN 5 ELSE 6 END) ASC, "ReceivedAtUtc" DESC, "Id" ASC) WHERE NOT "IsSpreadsheetContainer";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_StateOrderDesc_ReceivedAt_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDocuments_StateOrderDesc_ReceivedAt_Id" ON tenant."FormDocuments" ("TenantId", (CASE WHEN "State" = 'Received' THEN 0 WHEN "State" = 'Proposed' THEN 1 WHEN "State" = 'Unclassified' THEN 2 WHEN "State" = 'Confirmed' THEN 3 WHEN "State" = 'AutoLoaded' THEN 4 WHEN "State" = 'Discarded' THEN 5 ELSE 6 END) DESC, "ReceivedAtUtc" DESC, "Id" ASC) WHERE NOT "IsSpreadsheetContainer";""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_StateOrderAsc_ReceivedAt_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_StateOrderDesc_ReceivedAt_Id";""", suppressTransaction: true);
    }
}
