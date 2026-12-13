using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormDocumentReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<Guid>(
                name: "DuplicateOfId",
                schema: "tenant",
                table: "FormDocuments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DuplicateSignature",
                schema: "tenant",
                table: "FormDocuments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ExtractionOperationId",
                schema: "tenant",
                table: "FormDocuments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSpreadsheetContainer",
                schema: "tenant",
                table: "FormDocuments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PageCount",
                schema: "tenant",
                table: "FormDocuments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReadProviderAttemptedAtUtc",
                schema: "tenant",
                table: "FormDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReadQuotaKeysJson",
                schema: "tenant",
                table: "FormDocuments",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReadStartedAtUtc",
                schema: "tenant",
                table: "FormDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Sha256",
                schema: "tenant",
                table: "FormDocuments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SimilarityKey",
                schema: "tenant",
                table: "FormDocuments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDocuments" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDocuments" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDocuments" WHERE "ReadStartedAtUtc" IS NOT NULL OR "Sha256" IS NOT NULL) THEN RAISE EXCEPTION 'The document reading state has data.'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDocuments" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "DuplicateOfId",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "DuplicateSignature",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "ExtractionOperationId",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "IsSpreadsheetContainer",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "PageCount",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "ReadProviderAttemptedAtUtc",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "ReadQuotaKeysJson",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "ReadStartedAtUtc",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "Sha256",
                schema: "tenant",
                table: "FormDocuments");

            migrationBuilder.DropColumn(
                name: "SimilarityKey",
                schema: "tenant",
                table: "FormDocuments");
        }
    }
}
