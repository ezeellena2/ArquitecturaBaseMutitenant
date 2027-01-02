using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationBrandImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<Guid>(
                name: "LogoImageId",
                schema: "public_site",
                table: "PublicPages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrganizationBrandImages",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    CurrentFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrentWidth = table.Column<int>(type: "integer", nullable: true),
                    CurrentHeight = table.Column<int>(type: "integer", nullable: true),
                    CurrentTone = table.Column<int>(type: "integer", nullable: false),
                    PreviousFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreviousWidth = table.Column<int>(type: "integer", nullable: true),
                    PreviousHeight = table.Column<int>(type: "integer", nullable: true),
                    PreviousTone = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrganizationBrandImages", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_OrganizationBrandImages_StoredFiles_TenantId_CurrentFileId",
                        columns: x => new { x.TenantId, x.CurrentFileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrganizationBrandImages_StoredFiles_TenantId_PreviousFileId",
                        columns: x => new { x.TenantId, x.PreviousFileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrganizationBrandImages_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrandImages_TenantId_CurrentFileId",
                schema: "tenant",
                table: "OrganizationBrandImages",
                columns: new[] { "TenantId", "CurrentFileId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrandImages_TenantId_Kind",
                schema: "tenant",
                table: "OrganizationBrandImages",
                columns: new[] { "TenantId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrandImages_TenantId_PreviousFileId",
                schema: "tenant",
                table: "OrganizationBrandImages",
                columns: new[] { "TenantId", "PreviousFileId" });
            migrationBuilder.EnableTenantRls("tenant", "OrganizationBrandImages");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."OrganizationBrandImages" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // El dueño de la base no tiene organización y necesita ver la tabla antes de permitir la reversión.
            migrationBuilder.Sql("""LOCK TABLE tenant."OrganizationBrandImages" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."OrganizationBrandImages" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."OrganizationBrandImages") THEN RAISE EXCEPTION 'Organization brand images cannot be reverted with saved images'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."OrganizationBrandImages" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropTable(
                name: "OrganizationBrandImages",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "LogoImageId",
                schema: "public_site",
                table: "PublicPages");
        }
    }
}
