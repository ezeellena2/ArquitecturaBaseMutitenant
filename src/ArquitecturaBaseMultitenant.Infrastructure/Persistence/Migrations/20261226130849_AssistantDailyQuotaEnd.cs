using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Cuándo termina el día de cada fila del cupo diario de la IA, en la zona con la que se contó: así cambiar la zona horaria no
    /// abre otro cupo entero. Es aditiva y no recorre las tablas. La versión anterior no lee ni escribe la columna: mientras conviven,
    /// lo que cuente ella queda sin hora y vale en su propia fecha, como hasta ahora. El <c>Down</c> pierde solo esa hora.
    /// </summary>
    public partial class AssistantDailyQuotaEnd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAtUtc",
                schema: "platform",
                table: "AssistantPlatformKeyDailyQuotas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresAtUtc",
                schema: "tenant",
                table: "AssistantOwnKeyDailyQuotas",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "ExpiresAtUtc",
                schema: "platform",
                table: "AssistantPlatformKeyDailyQuotas");

            migrationBuilder.DropColumn(
                name: "ExpiresAtUtc",
                schema: "tenant",
                table: "AssistantOwnKeyDailyQuotas");
        }
    }
}
