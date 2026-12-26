using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Cuándo se vuelve a intentar el reemplazo de una copia retenida que falló: así los avisos repetidos no la intentan cada uno por su
    /// cuenta. Es aditiva y no recorre la tabla. La versión anterior no la lee ni la escribe: mientras conviven, vuelve a intentar cada hora.
    /// </summary>
    public partial class ConsumerRetentionRetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "RetryAtUtc",
                schema: "identity",
                table: "ConsumerDataRetentions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "RetryAtUtc",
                schema: "identity",
                table: "ConsumerDataRetentions");
        }
    }
}
