using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Comprueba las filas anteriores sin frenar lecturas ni escrituras.</summary>
    public partial class ValidateMembershipOpenPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""ALTER TABLE tenant."Members" VALIDATE CONSTRAINT "CK_Members_OpenPeriod";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La restricción sigue vigente. La retira la migración que la creó.
        }
    }
}
