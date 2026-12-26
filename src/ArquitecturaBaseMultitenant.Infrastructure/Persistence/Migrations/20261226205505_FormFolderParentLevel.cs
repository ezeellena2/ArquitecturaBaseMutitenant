using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>
/// Una subcarpeta no puede quedar sin el dato que ata su nivel. La regla anterior comparaba con <c>= true</c>, que da nulo si el dato falta, y
/// PostgreSQL deja pasar un CHECK nulo; la clave de tres columnas contra el padre tampoco se revisa con una vacía. La aplicación siempre escribe
/// los dos juntos: solo se colaba por SQL. Las filas que ya están las valida la migración siguiente.
/// </summary>
public partial class FormFolderParentLevel : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" DROP CONSTRAINT "CK_FormFolders_ParentIsRoot";""");
        migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" ADD CONSTRAINT "CK_FormFolders_ParentIsRoot" CHECK (("ParentFolderId" IS NULL AND "ParentIsRoot" IS NULL) OR ("ParentFolderId" IS NOT NULL AND "ParentIsRoot" IS TRUE)) NOT VALID;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" DROP CONSTRAINT "CK_FormFolders_ParentIsRoot";""");
        migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" ADD CONSTRAINT "CK_FormFolders_ParentIsRoot" CHECK (("ParentFolderId" IS NULL AND "ParentIsRoot" IS NULL) OR ("ParentFolderId" IS NOT NULL AND "ParentIsRoot" = true)) NOT VALID;""");
    }
}
