using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormActionDeliveryEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "FormActionDeliveryEvents",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormActionDeliveryEvents", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormActionDeliveryEvents_FormActionExecutions_TenantId_Exec~",
                        columns: x => new { x.TenantId, x.ExecutionId },
                        principalSchema: "tenant",
                        principalTable: "FormActionExecutions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormActionDeliveryEvents_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormActionDeliveryEvents_TenantId_ExecutionId",
                schema: "tenant",
                table: "FormActionDeliveryEvents",
                columns: new[] { "TenantId", "ExecutionId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormActionDeliveryEvents_TenantId_RecordId_AtUtc_Id",
                schema: "tenant",
                table: "FormActionDeliveryEvents",
                columns: new[] { "TenantId", "RecordId", "AtUtc", "Id" });

            // El historial de entrega se conserva igual que una entrada de auditoría.
            migrationBuilder.EnableTenantRls("tenant", "FormActionDeliveryEvents");
            migrationBuilder.PreventUpdateDelete("tenant", "FormActionDeliveryEvents");
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE tenant."FormActionDeliveryEvents" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormActionDeliveryEvents" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormActionDeliveryEvents" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormActionDeliveryEvents") THEN RAISE EXCEPTION 'FormActionDeliveryEvents cannot be reverted with saved delivery history'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormActionDeliveryEvents" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormActionDeliveryEvents",
                schema: "tenant");
        }
    }
}
