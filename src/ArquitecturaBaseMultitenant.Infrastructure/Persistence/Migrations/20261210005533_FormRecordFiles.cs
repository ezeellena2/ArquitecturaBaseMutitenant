using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormRecordFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // ADR 0060: la tabla es aditiva. Las respuestas con archivos se habilitan en el despliegue coordinado de la E10.
            migrationBuilder.CreateTable(
                name: "FormRecordFiles",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    FieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<short>(type: "smallint", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRecordFiles", x => new { x.TenantId, x.RecordId, x.FieldId, x.Position });
                    table.CheckConstraint("CK_FormRecordFiles_Position", "\"Position\" >= 0");
                    table.ForeignKey(
                        name: "FK_FormRecordFiles_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecordFiles_StoredFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecordFiles_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRls("tenant", "FormRecordFiles");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormRecordFiles" TO mt_app;""");

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordFiles_TenantId_FileId",
                schema: "tenant",
                table: "FormRecordFiles",
                columns: new[] { "TenantId", "FileId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormRecordFiles" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormRecordFiles" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormRecordFiles") THEN RAISE EXCEPTION 'Form record file links cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormRecordFiles" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormRecordFiles",
                schema: "tenant");
        }
    }
}
