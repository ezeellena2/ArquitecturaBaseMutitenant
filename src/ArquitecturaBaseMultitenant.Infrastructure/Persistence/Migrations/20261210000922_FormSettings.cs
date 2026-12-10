using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // ADR 0060: el tope es aditivo y los valores Photo/Document del borrador esperan el despliegue coordinado de la E10.
            migrationBuilder.AddColumn<int>(
                name: "MaxFileBytes",
                schema: "tenant",
                table: "FormVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FormOrganizationSettings",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaxFileMiB = table.Column<short>(type: "smallint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormOrganizationSettings", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FormOrganizationSettings_MaxFileMiB", "\"MaxFileMiB\" BETWEEN 1 AND 25");
                    table.ForeignKey(
                        name: "FK_FormOrganizationSettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRls("tenant", "FormOrganizationSettings");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormOrganizationSettings" TO mt_app;""");

            migrationBuilder.CreateTable(
                name: "FormPlatformSettings",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MaxFileMiB = table.Column<short>(type: "smallint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormPlatformSettings", x => x.Id);
                    table.CheckConstraint("CK_FormPlatformSettings_MaxFileMiB", "\"MaxFileMiB\" BETWEEN 1 AND 25");
                    table.CheckConstraint("CK_FormPlatformSettings_Singleton", "\"Id\" = '00000000-0000-0000-0000-000000000019'");
                });

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE platform."FormPlatformSettings" TO mt_app;""");

            migrationBuilder.CreateIndex(
                name: "IX_FormOrganizationSettings_TenantId",
                schema: "tenant",
                table: "FormOrganizationSettings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormOrganizationSettings", platform."FormPlatformSettings", tenant."FormVersions" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormOrganizationSettings" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormVersions" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormOrganizationSettings") OR EXISTS (SELECT 1 FROM platform."FormPlatformSettings") OR EXISTS (SELECT 1 FROM tenant."FormVersions" WHERE "MaxFileBytes" IS NOT NULL) THEN RAISE EXCEPTION 'Form file settings and sealed limits cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormOrganizationSettings" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormVersions" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormOrganizationSettings",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormPlatformSettings",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "MaxFileBytes",
                schema: "tenant",
                table: "FormVersions");
        }
    }
}
