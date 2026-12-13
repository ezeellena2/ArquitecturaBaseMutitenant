using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class ValidateFormDocumentSettingsLimits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormOrganizationSettings" VALIDATE CONSTRAINT "CK_FormOrganizationSettings_DocumentLimits";""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE platform."FormPlatformSettings" VALIDATE CONSTRAINT "CK_FormPlatformSettings_DocumentLimits";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {

    }
}
