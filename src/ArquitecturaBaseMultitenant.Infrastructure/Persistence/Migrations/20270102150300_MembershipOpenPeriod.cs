using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Exige el período en cada membresía abierta desde ahora, sin recorrer la tabla con el bloqueo tomado.</summary>
    public partial class MembershipOpenPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""ALTER TABLE tenant."Members" ADD CONSTRAINT "CK_Members_OpenPeriod" CHECK (("Status" IN ('Active', 'Inactive')) = ("PeriodId" IS NOT NULL)) NOT VALID;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.DropCheckConstraint(
                name: "CK_Members_OpenPeriod",
                schema: "tenant",
                table: "Members");
        }
    }
}
