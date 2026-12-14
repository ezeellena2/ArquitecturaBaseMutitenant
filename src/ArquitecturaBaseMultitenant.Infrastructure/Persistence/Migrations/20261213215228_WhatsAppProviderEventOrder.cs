using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-676: la hora de Meta del último aviso aplicado al estado y, aparte, a la categoría de una plantilla, y a la calificación
    /// y, aparte, a la bandera de calidad del número, para que un aviso viejo que llega tarde no pise uno nuevo. Son columnas
    /// nulas que solo ordenan: la versión anterior las ignora, una fila sin hora acepta el próximo aviso, y el <c>Down</c> las
    /// borra sin daño.
    /// </summary>
    public partial class WhatsAppProviderEventOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "CategoryEventAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StatusEventAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "QualityFlagEventAtUtc",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "QualityRatingEventAtUtc",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.DropColumn(
                name: "CategoryEventAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "StatusEventAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "QualityFlagEventAtUtc",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "QualityRatingEventAtUtc",
                schema: "identity",
                table: "WhatsAppChannels");
        }
    }
}
