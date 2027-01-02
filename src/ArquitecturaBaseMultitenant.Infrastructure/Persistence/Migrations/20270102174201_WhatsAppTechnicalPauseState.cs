using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// La pausa técnica de WhatsApp (B13): qué entrada y qué respuesta esperaron por ella, y qué chat volvió a esperar a una persona. Son
    /// columnas nulas que la versión anterior ignora, y al volver atrás solo se pierde esa marca.
    /// </summary>
    public partial class WhatsAppTechnicalPauseState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<bool>(
                name: "DeferredForPause",
                schema: "identity",
                table: "WhatsAppMessages",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AutomaticReplyOutboxId",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WaitingAfterPauseMessageId",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DeferredForPause",
                schema: "platform",
                table: "OutboxMessages",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ExpiredBeforeSend",
                schema: "platform",
                table: "OutboxMessages",
                type: "boolean",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "DeferredForPause",
                schema: "identity",
                table: "WhatsAppMessages");

            migrationBuilder.DropColumn(
                name: "AutomaticReplyOutboxId",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "WaitingAfterPauseMessageId",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "DeferredForPause",
                schema: "platform",
                table: "OutboxMessages");

            migrationBuilder.DropColumn(
                name: "ExpiredBeforeSend",
                schema: "platform",
                table: "OutboxMessages");
        }
    }
}
