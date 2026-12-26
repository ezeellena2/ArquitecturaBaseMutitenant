using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>Revisa las carpetas que ya estaban contra la regla del nivel, sin frenar lecturas ni escrituras.</summary>
public partial class ValidateFormFolderParentLevel : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" VALIDATE CONSTRAINT "CK_FormFolders_ParentIsRoot";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
