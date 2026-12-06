using System;
using Microsoft.EntityFrameworkCore.Migrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>El reporte de los mensajes del asistente (ADR 0074, pilar 2): tabla nueva, aditiva, como la de las propuestas.</summary>
    public partial class AssistantReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "AssistantReports",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Dataset = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DatasetVersion = table.Column<int>(type: "integer", nullable: false),
                    Query = table.Column<string>(type: "jsonb", nullable: false),
                    SubjectUserIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantReports", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_AssistantReports_AssistantMessages_TenantId_ConversationId_~",
                        columns: x => new { x.TenantId, x.ConversationId, x.MessageId },
                        principalSchema: "tenant",
                        principalTable: "AssistantMessages",
                        principalColumns: new[] { "TenantId", "ConversationId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AssistantReports_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Privado de su dueño, con RLS forzado como los mensajes y las propuestas.
            migrationBuilder.EnableTenantRls("tenant", "AssistantReports");
            // La Api corre como mt_app, como en las demás tablas del asistente.
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"AssistantReports\" TO mt_app;");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantReports_TenantId_ConversationId_MessageId",
                schema: "tenant",
                table: "AssistantReports",
                columns: new[] { "TenantId", "ConversationId", "MessageId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Un reporte guardado no existe en el esquema de antes: se niega antes que borrarlo, antes de cualquier DDL (guía de
            // migración, paso 4), como AssistantProposals. Sin NO FORCE la guarda no vería ninguno; si se niega, la RLS sigue forzada.
            migrationBuilder.Sql("""
                LOCK TABLE tenant."AssistantReports" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."AssistantReports" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantReports") THEN RAISE EXCEPTION 'A saved assistant report cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."AssistantReports" FORCE ROW LEVEL SECURITY;
                """);

            migrationBuilder.DropTable(
                name: "AssistantReports",
                schema: "tenant");
        }
    }
}
