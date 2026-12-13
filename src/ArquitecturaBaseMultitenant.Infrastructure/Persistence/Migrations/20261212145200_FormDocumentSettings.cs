using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class FormDocumentSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR 0060: columnas aditivas sin default SQL. Las filas y versiones anteriores conservan su comportamiento.
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""ALTER TABLE tenant."FormOrganizationSettings" ADD COLUMN "LoadsPerSpreadsheet" integer, ADD COLUMN "PdfPages" integer, ADD COLUMN "RereadsPerPersonPerDay" integer, ADD COLUMN "SimilarDocumentsToSuggest" integer, ADD COLUMN "ProposedExpiryDays" integer, ADD COLUMN "DiscardedRetentionDays" integer, ADD CONSTRAINT "CK_FormOrganizationSettings_DocumentLimits" CHECK ("LoadsPerSpreadsheet" BETWEEN 1 AND 10 AND "PdfPages" BETWEEN 1 AND 10 AND "RereadsPerPersonPerDay" BETWEEN 1 AND 100 AND "SimilarDocumentsToSuggest" BETWEEN 2 AND 20 AND "ProposedExpiryDays" BETWEEN 1 AND 3650 AND "DiscardedRetentionDays" BETWEEN 1 AND 3650) NOT VALID;""");
        migrationBuilder.Sql("""ALTER TABLE platform."FormPlatformSettings" ADD COLUMN "MaxLoadsPerSpreadsheet" integer, ADD COLUMN "MaxPdfPages" integer, ADD COLUMN "MaxRereadsPerPersonPerDay" integer, ADD COLUMN "MaxSimilarDocumentsToSuggest" integer, ADD COLUMN "MaxProposedExpiryDays" integer, ADD COLUMN "MaxDiscardedRetentionDays" integer, ADD CONSTRAINT "CK_FormPlatformSettings_DocumentLimits" CHECK ("MaxLoadsPerSpreadsheet" BETWEEN 1 AND 10 AND "MaxPdfPages" BETWEEN 1 AND 10 AND "MaxRereadsPerPersonPerDay" BETWEEN 1 AND 100 AND "MaxSimilarDocumentsToSuggest" BETWEEN 2 AND 20 AND "MaxProposedExpiryDays" BETWEEN 1 AND 3650 AND "MaxDiscardedRetentionDays" BETWEEN 1 AND 3650) NOT VALID;""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormOrganizationSettings", platform."FormPlatformSettings" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormOrganizationSettings" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormOrganizationSettings" WHERE "LoadsPerSpreadsheet" IS NOT NULL OR "PdfPages" IS NOT NULL OR "RereadsPerPersonPerDay" IS NOT NULL OR "SimilarDocumentsToSuggest" IS NOT NULL OR "ProposedExpiryDays" IS NOT NULL OR "DiscardedRetentionDays" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."FormPlatformSettings" WHERE "MaxLoadsPerSpreadsheet" IS NOT NULL OR "MaxPdfPages" IS NOT NULL OR "MaxRereadsPerPersonPerDay" IS NOT NULL OR "MaxSimilarDocumentsToSuggest" IS NOT NULL OR "MaxProposedExpiryDays" IS NOT NULL OR "MaxDiscardedRetentionDays" IS NOT NULL) THEN RAISE EXCEPTION 'Document settings are in use and cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormOrganizationSettings" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."FormOrganizationSettings" DROP CONSTRAINT "CK_FormOrganizationSettings_DocumentLimits", DROP COLUMN "LoadsPerSpreadsheet", DROP COLUMN "PdfPages", DROP COLUMN "RereadsPerPersonPerDay", DROP COLUMN "SimilarDocumentsToSuggest", DROP COLUMN "ProposedExpiryDays", DROP COLUMN "DiscardedRetentionDays";""");
        migrationBuilder.Sql("""ALTER TABLE platform."FormPlatformSettings" DROP CONSTRAINT "CK_FormPlatformSettings_DocumentLimits", DROP COLUMN "MaxLoadsPerSpreadsheet", DROP COLUMN "MaxPdfPages", DROP COLUMN "MaxRereadsPerPersonPerDay", DROP COLUMN "MaxSimilarDocumentsToSuggest", DROP COLUMN "MaxProposedExpiryDays", DROP COLUMN "MaxDiscardedRetentionDays";""");
    }
}
