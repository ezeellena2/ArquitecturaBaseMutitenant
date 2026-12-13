using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class ValidateAssistantProposalKind : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // La validación no cambia la restricción que el paso anterior ya aplica a cada escritura.
        migrationBuilder.Sql("""ALTER TABLE tenant."AssistantProposals" VALIDATE CONSTRAINT "CK_AssistantProposals_KindContent";""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {

    }
}
