using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-23: revoca <c>DELETE</c> a <c>mt_app</c> sobre las once tablas globales de referencia en <c>platform</c>
    /// (conserva <c>SELECT, INSERT, UPDATE</c> porque <c>SeedDatabaseAsync</c> ejecuta <c>ReferenceDataSeeder</c> al
    /// arrancar con <c>mt_app</c> avanzando generaciones de caché bajo ADR 0052) y revoca <c>UPDATE, DELETE</c> sobre
    /// <c>tenant."AuditEntries"</c> como defensa en profundidad junto al trigger <c>prevent_update_delete</c>.
    /// </summary>
    public partial class RestrictRuntimeReferenceAndAuditPrivileges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""REVOKE DELETE ON TABLE platform."Countries", platform."CountryTranslations", platform."Currencies", platform."CurrencyTranslations", platform."Cultures", platform."CultureTranslations", platform."TimeZones", platform."TimeZoneTranslations", platform."TimeZoneCountries", platform."TaxIdTypes", platform."TaxIdTypeTranslations" FROM mt_app;""");
            migrationBuilder.Sql("""REVOKE UPDATE, DELETE ON TABLE tenant."AuditEntries" FROM mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""GRANT DELETE ON TABLE platform."Countries", platform."CountryTranslations", platform."Currencies", platform."CurrencyTranslations", platform."Cultures", platform."CultureTranslations", platform."TimeZones", platform."TimeZoneTranslations", platform."TimeZoneCountries", platform."TaxIdTypes", platform."TaxIdTypeTranslations" TO mt_app;""");
            migrationBuilder.Sql("""GRANT UPDATE, DELETE ON TABLE tenant."AuditEntries" TO mt_app;""");
        }
    }
}
