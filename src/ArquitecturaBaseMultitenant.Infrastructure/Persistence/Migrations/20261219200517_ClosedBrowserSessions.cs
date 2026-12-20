using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClosedBrowserSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // KAN-739: los cierres de «Salir». Tabla nueva y aditiva (ADR 0060): la versión anterior no la lee ni la escribe, y
            // sin filas se comporta como hasta ahora.
            migrationBuilder.CreateTable(
                name: "ClosedBrowserSessions",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionIdHash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    KeepUntilUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClosedBrowserSessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClosedBrowserSessions_KeepUntilUtc",
                schema: "identity",
                table: "ClosedBrowserSessions",
                column: "KeepUntilUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ClosedBrowserSessions_SessionIdHash",
                schema: "identity",
                table: "ClosedBrowserSessions",
                column: "SessionIdHash",
                unique: true);

            // UPDATE: la poda bloquea el lote con FOR UPDATE SKIP LOCKED, y PostgreSQL lo exige aunque nunca se actualice una fila.
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE identity."ClosedBrowserSessions" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Perder un cierre permitiría volver a usar una cookie anterior. El bloqueo cubre la comprobación y el DROP.
            migrationBuilder.Sql("""
                LOCK TABLE identity."ClosedBrowserSessions" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM identity."ClosedBrowserSessions") THEN RAISE EXCEPTION 'Closed browser sessions cannot be represented by the previous schema.'; END IF; END $$;
                """);

            migrationBuilder.DropTable(
                name: "ClosedBrowserSessions",
                schema: "identity");
        }
    }
}
