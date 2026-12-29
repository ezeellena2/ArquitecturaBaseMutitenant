using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationBrands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "OrganizationBrands",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Primary = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Menu = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    MenuAccent = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    TopBar = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Header = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    AlternateRow = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Font = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrganizationBrands", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_OrganizationBrands_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrganizationBrandRevisions",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BrandId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    SavedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SavedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    SavedByIntegrationCredentialId = table.Column<Guid>(type: "uuid", nullable: true),
                    Primary = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Menu = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    MenuAccent = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    TopBar = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Header = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    AlternateRow = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Font = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrganizationBrandRevisions", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_OrganizationBrandRevisions_AspNetUsers_SavedByUserId",
                        column: x => x.SavedByUserId,
                        principalSchema: "identity",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrganizationBrandRevisions_OrganizationBrands_TenantId_Bran~",
                        columns: x => new { x.TenantId, x.BrandId },
                        principalSchema: "tenant",
                        principalTable: "OrganizationBrands",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrandRevisions_SavedByUserId",
                schema: "tenant",
                table: "OrganizationBrandRevisions",
                column: "SavedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrandRevisions_TenantId_BrandId",
                schema: "tenant",
                table: "OrganizationBrandRevisions",
                columns: new[] { "TenantId", "BrandId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrandRevisions_TenantId_Number",
                schema: "tenant",
                table: "OrganizationBrandRevisions",
                columns: new[] { "TenantId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationBrands_TenantId",
                schema: "tenant",
                table: "OrganizationBrands",
                column: "TenantId",
                unique: true);
            migrationBuilder.EnableTenantRls("tenant", "OrganizationBrands");
            migrationBuilder.EnableTenantRls("tenant", "OrganizationBrandRevisions");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."OrganizationBrands", tenant."OrganizationBrandRevisions" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // El dueño de la base no tiene organización y necesita ver las dos tablas antes de permitir la reversión.
            migrationBuilder.Sql("""LOCK TABLE tenant."OrganizationBrands", tenant."OrganizationBrandRevisions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."OrganizationBrands" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."OrganizationBrandRevisions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."OrganizationBrands") OR EXISTS (SELECT 1 FROM tenant."OrganizationBrandRevisions") THEN RAISE EXCEPTION 'Organization brands cannot be reverted with saved choices'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."OrganizationBrands" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."OrganizationBrandRevisions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropTable(
                name: "OrganizationBrandRevisions",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "OrganizationBrands",
                schema: "tenant");
        }
    }
}
