using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // E26 (ADR 0060): solo agrega tablas nuevas. La versión anterior no las conoce y sigue igual; si borra un catálogo, la
            // cascada quita sus vínculos.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "FormFolders",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ParentFolderId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsRoot = table.Column<bool>(type: "boolean", nullable: false),
                    ParentIsRoot = table.Column<bool>(type: "boolean", nullable: true),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NameNormalized = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Icon = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SystemKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormFolders", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FormFolders_IsRoot", "\"IsRoot\" = (\"ParentFolderId\" IS NULL)");
                    table.CheckConstraint("CK_FormFolders_NoSelfParent", "\"ParentFolderId\" IS DISTINCT FROM \"Id\"");
                    table.CheckConstraint("CK_FormFolders_ParentIsRoot", "(\"ParentFolderId\" IS NULL AND \"ParentIsRoot\" IS NULL) OR (\"ParentFolderId\" IS NOT NULL AND \"ParentIsRoot\" = true)");
                    table.ForeignKey(
                        name: "FK_FormFolders_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // EF modela al padre con dos columnas, porque IsRoot cambia al mover una carpeta y no puede ser parte de una clave del
            // modelo (FormFolderConfiguration). Acá la clave lleva también IsRoot: el padre tiene que ser de primer nivel, y así la base
            // impide sola el tercer nivel y los ciclos, sin triggers.
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" ADD CONSTRAINT "AK_FormFolders_TenantId_Id_IsRoot" UNIQUE ("TenantId", "Id", "IsRoot");""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" ADD CONSTRAINT "FK_FormFolders_Parent" FOREIGN KEY ("TenantId", "ParentFolderId", "ParentIsRoot") REFERENCES tenant."FormFolders" ("TenantId", "Id", "IsRoot") ON DELETE RESTRICT;""");

            migrationBuilder.CreateTable(
                name: "FormFolderCatalogs",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FolderId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AssignedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormFolderCatalogs", x => new { x.TenantId, x.FolderId, x.CatalogId });
                    table.ForeignKey(
                        name: "FK_FormFolderCatalogs_FormCatalogs_TenantId_CatalogId",
                        columns: x => new { x.TenantId, x.CatalogId },
                        principalSchema: "tenant",
                        principalTable: "FormCatalogs",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormFolderCatalogs_FormFolders_TenantId_FolderId",
                        columns: x => new { x.TenantId, x.FolderId },
                        principalSchema: "tenant",
                        principalTable: "FormFolders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FormFolderForms",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FolderId = table.Column<Guid>(type: "uuid", nullable: false),
                    FormId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AssignedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormFolderForms", x => new { x.TenantId, x.FolderId, x.FormId });
                    table.ForeignKey(
                        name: "FK_FormFolderForms_FormDefinitions_TenantId_FormId",
                        columns: x => new { x.TenantId, x.FormId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormFolderForms_FormFolders_TenantId_FolderId",
                        columns: x => new { x.TenantId, x.FolderId },
                        principalSchema: "tenant",
                        principalTable: "FormFolders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormFolderCatalogs_TenantId_CatalogId_FolderId",
                schema: "tenant",
                table: "FormFolderCatalogs",
                columns: new[] { "TenantId", "CatalogId", "FolderId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormFolderForms_TenantId_FormId_FolderId",
                schema: "tenant",
                table: "FormFolderForms",
                columns: new[] { "TenantId", "FormId", "FolderId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormFolders_TenantId_ParentFolderId_Name_Id",
                schema: "tenant",
                table: "FormFolders",
                columns: new[] { "TenantId", "ParentFolderId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_FormFolders_TenantId_Parent_Name",
                schema: "tenant",
                table: "FormFolders",
                columns: new[] { "TenantId", "ParentFolderId", "NameNormalized" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "UX_FormFolders_TenantId_SystemKey",
                schema: "tenant",
                table: "FormFolders",
                columns: new[] { "TenantId", "SystemKey" },
                unique: true,
                filter: "\"SystemKey\" IS NOT NULL");

            migrationBuilder.Sql("""CREATE INDEX "IX_FormFolders_Search_Name" ON tenant."FormFolders" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""");

            migrationBuilder.EnableTenantRls("tenant", "FormFolders");
            migrationBuilder.EnableTenantRls("tenant", "FormFolderForms");
            migrationBuilder.EnableTenantRls("tenant", "FormFolderCatalogs");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormFolders", tenant."FormFolderForms", tenant."FormFolderCatalogs" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Con carpetas guardadas no se revierte. Quien migra no tiene organización: mira sin la RLS forzada, en la misma transacción.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormFolderCatalogs", tenant."FormFolderForms", tenant."FormFolders" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolderCatalogs" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolderForms" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormFolders") OR EXISTS (SELECT 1 FROM tenant."FormFolderForms") OR EXISTS (SELECT 1 FROM tenant."FormFolderCatalogs") THEN RAISE EXCEPTION 'FormFolders cannot be reverted with saved folders or links'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolderCatalogs" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolderForms" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormFolders" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormFolderCatalogs",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormFolderForms",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormFolders",
                schema: "tenant");
        }
    }
}
