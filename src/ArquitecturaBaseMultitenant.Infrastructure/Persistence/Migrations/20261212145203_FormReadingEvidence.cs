using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class FormReadingEvidence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_ReadingEvidence";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_FormDocuments_ReadingEvidence" ON tenant."FormDocuments" ("TenantId", "DefinitionId", "ReviewedAtUtc", "Id") WHERE "State" = 'Confirmed' AND "ReviewedAtUtc" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<Guid[]>(name: "ReadFieldIds", schema: "tenant", table: "FormDocuments", type: "uuid[]", nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormDocuments" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDocuments" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDocuments" WHERE "ReadFieldIds" IS NOT NULL) THEN RAISE EXCEPTION 'Form document reading evidence cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormDocuments" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.DropIndex(name: "IX_FormDocuments_ReadingEvidence", table: "FormDocuments", schema: "tenant");
        migrationBuilder.DropColumn(name: "ReadFieldIds", schema: "tenant", table: "FormDocuments");
    }
}
