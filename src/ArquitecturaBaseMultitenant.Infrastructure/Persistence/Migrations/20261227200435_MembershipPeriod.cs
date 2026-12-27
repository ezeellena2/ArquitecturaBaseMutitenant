using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Agrega solo la columna para soltar el bloqueo antes de repartir los períodos.</summary>
    public partial class MembershipPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<Guid>(
                name: "PeriodId",
                schema: "tenant",
                table: "Members",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // N0 no tiene consumidores. Al volver a subir se regenera el dato técnico de cada membresía abierta.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.DropColumn(
                name: "PeriodId",
                schema: "tenant",
                table: "Members");
        }
    }
}
