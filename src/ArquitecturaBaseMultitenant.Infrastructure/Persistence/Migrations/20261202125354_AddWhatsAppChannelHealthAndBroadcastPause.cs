using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-52: la salud del número (restricción de Meta con su plazo o permanente, la hora del último
    /// <c>account_update</c> aplicado y la calidad) y la pausa de una difusión (cuándo, por qué número y por qué). Los estados
    /// nuevos <c>ReconnectRequired</c> y <c>Restricted</c> del número y <c>Paused</c> de la difusión son texto como los demás. La
    /// 0060 pide leer un valor nuevo un despliegue antes de escribirlo; esta migración lo escribe en el mismo (excepción anotada
    /// de esta etapa: todavía no hay despliegue, 123). <c>AccountEventAtUtc</c> se lee aunque falte: una fila sin hora acepta el
    /// próximo evento. Al volver a la imagen anterior, un estado o un dato que ella no conoce la haría fallar o lo perdería: el
    /// <c>Down</c> se niega si hay alguno, antes de cualquier DDL; la hora del último evento solo ordena y se pierde sin daño.
    /// </summary>
    public partial class AddWhatsAppChannelHealthAndBroadcastPause : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "AccountEventAtUtc",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPermanentlyRestricted",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "QualityFlagged",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "QualityRating",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<DateTime>(
                name: "RestrictedUntilUtc",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PausedAtUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PausedChannelId",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PausedReason",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE identity."WhatsAppChannels" IN ACCESS EXCLUSIVE MODE; LOCK TABLE tenant."WhatsAppBroadcasts" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."WhatsAppBroadcasts" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppChannels" WHERE "Status" IN ('ReconnectRequired', 'Restricted') OR "QualityRating" <> 'Unknown' OR "QualityFlagged" OR "IsPermanentlyRestricted" OR "RestrictedUntilUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppBroadcasts" WHERE "Status" = 'Paused' OR "PausedChannelId" IS NOT NULL OR "PausedReason" IS NOT NULL OR "PausedAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsApp channel health or paused broadcast data cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."WhatsAppBroadcasts" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "AccountEventAtUtc",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "IsPermanentlyRestricted",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "QualityFlagged",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "QualityRating",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "RestrictedUntilUtc",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "PausedAtUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "PausedChannelId",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "PausedReason",
                schema: "tenant",
                table: "WhatsAppBroadcasts");
        }
    }
}
