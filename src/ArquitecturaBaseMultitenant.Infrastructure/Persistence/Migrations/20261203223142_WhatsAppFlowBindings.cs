using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppFlowBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "WhatsAppFlowBindings",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    WabaId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MetaFlowId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    FlowName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Step = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Profile = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    FlowJsonHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FieldMap = table.Column<string>(type: "jsonb", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppFlowBindings", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppFlowBindings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowBindings_MetaFlowId",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                column: "MetaFlowId",
                unique: true,
                filter: "\"MetaFlowId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowBindings_TenantId_PublicationId",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                columns: new[] { "TenantId", "PublicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowBindings_TenantId_VersionId_WabaId",
                schema: "tenant",
                table: "WhatsAppFlowBindings",
                columns: new[] { "TenantId", "VersionId", "WabaId" },
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "WhatsAppFlowBindings");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"WhatsAppFlowBindings\" TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Si existe un vínculo de Flow en Meta, se niega antes de cualquier DDL para no perder rastreo.
            migrationBuilder.Sql("LOCK TABLE tenant.\"WhatsAppFlowBindings\" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant.\"WhatsAppFlowBindings\" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant.\"WhatsAppFlowBindings\") THEN RAISE EXCEPTION 'A WhatsApp Flow binding cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant.\"WhatsAppFlowBindings\" FORCE ROW LEVEL SECURITY;");

            migrationBuilder.DropTable(
                name: "WhatsAppFlowBindings",
                schema: "tenant");
        }
    }
}
