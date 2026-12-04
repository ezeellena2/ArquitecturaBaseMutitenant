using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// E14 (B9, §3 y §6.7): persiste <c>ProtectedFlowResponse</c> (cifrado con <c>IPayloadProtector</c>, hasta 24 KiB) en
    /// <c>identity."WhatsAppMessages"</c> para procesar respuestas <c>interactive.nfm_reply</c> en fases separadas sin pasar por el bot.
    /// Excepción T27 de ADR 0060: <c>nfm_reply</c> y <c>WhatsAppChatMessageKind.Form</c> se escriben en el mismo despliegue que los lee,
    /// porque no hay un valor neutro y todavía no hay despliegue a producción (la E10 va después del bloque).
    /// </summary>
    public partial class WhatsAppFlowReplies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "ProtectedFlowResponse",
                schema: "identity",
                table: "WhatsAppMessages",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE identity."WhatsAppMessages" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppMessages" WHERE "ProtectedFlowResponse" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsApp Flow reply payloads cannot be represented by the previous schema.'; END IF; END $$;""");

            migrationBuilder.DropColumn(
                name: "ProtectedFlowResponse",
                schema: "identity",
                table: "WhatsAppMessages");
        }
    }
}
