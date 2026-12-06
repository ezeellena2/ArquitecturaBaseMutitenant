using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Datos de las personas, E16 (§Datos de la spec): <c>FormPersonDataDefinitions</c> y <c>FormPersonDataValues</c> en <c>tenant</c>,
    /// con RLS y el <c>GRANT</c> a <c>mt_app</c>. El nombre y la clave de un dato son únicos por organización, también entre los dados
    /// de baja, y hay una sola fila de valores por miembro (<c>UniqueKeys</c>). Excepción de ADR 0060: las tablas, y <c>role</c> y
    /// <c>recipientFilters</c> en el jsonb de los catálogos (E13) y de los formularios (E14), se agregan y se escriben en el mismo
    /// despliegue porque todavía no hay despliegue activo (la E10 va después del bloque, decisión 123) y volver a la imagen anterior no
    /// aplica. Por eso el <c>Down</c> se niega si hay un dato o un valor guardado: la imagen anterior no los representa.
    /// </summary>
    public partial class FormPersonData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "FormPersonDataDefinitions",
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
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NameNormalized = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormPersonDataDefinitions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FormPersonDataDefinitions_CatalogId_Type", "(\"Type\" = 'Catalog') = (\"CatalogId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_FormPersonDataDefinitions_FormCatalogs_TenantId_CatalogId",
                        columns: x => new { x.TenantId, x.CatalogId },
                        principalSchema: "tenant",
                        principalTable: "FormCatalogs",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormPersonDataDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormPersonDataValues",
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
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    Values = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormPersonDataValues", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormPersonDataValues_Members_TenantId_MemberId",
                        columns: x => new { x.TenantId, x.MemberId },
                        principalSchema: "tenant",
                        principalTable: "Members",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormPersonDataValues_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_CatalogId",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "CatalogId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_IsActive_Id",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "IsActive", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_Key",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_Name_Id",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_NameNormalized",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "NameNormalized" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_Position_Id",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "Position", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataDefinitions_TenantId_Type_Id",
                schema: "tenant",
                table: "FormPersonDataDefinitions",
                columns: new[] { "TenantId", "Type", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataValues_TenantId_MemberId",
                schema: "tenant",
                table: "FormPersonDataValues",
                columns: new[] { "TenantId", "MemberId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormPersonDataValues_Values",
                schema: "tenant",
                table: "FormPersonDataValues",
                column: "Values")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            // El listado y los datos para un filtro buscan por el nombre o la clave con la expresión de ApplySearch
            // (paginado-y-busqueda.md); las tablas son nuevas y están vacías, así que van en la transacción de la migración.
            migrationBuilder.Sql("""CREATE INDEX "IX_FormPersonDataDefinitions_Search_Name" ON tenant."FormPersonDataDefinitions" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_FormPersonDataDefinitions_Search_Key" ON tenant."FormPersonDataDefinitions" USING gin (public.f_unaccent(lower("Key")) public.gin_trgm_ops);""");

            migrationBuilder.EnableTenantRls("tenant", "FormPersonDataDefinitions");
            migrationBuilder.EnableTenantRls("tenant", "FormPersonDataValues");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormPersonDataDefinitions", tenant."FormPersonDataValues" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Un dato o un valor guardado se perdería: se niega antes de cualquier DDL (guía de migración, paso 4). Las dos tablas
            // fuerzan la RLS también para su dueño, que corre la migración sin organización: la guarda mira entre NO FORCE y FORCE, en
            // la transacción de la migración, así que si se niega la RLS sigue forzada. Una fila de valores vacía ({}) no guarda nada.
            migrationBuilder.Sql("""LOCK TABLE tenant."FormPersonDataDefinitions", tenant."FormPersonDataValues" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormPersonDataDefinitions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormPersonDataValues" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormPersonDataDefinitions") THEN RAISE EXCEPTION 'A person data item cannot be represented by the previous schema.'; END IF; IF EXISTS (SELECT 1 FROM tenant."FormPersonDataValues" WHERE "Values" <> '{}'::jsonb) THEN RAISE EXCEPTION 'A person data value cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormPersonDataValues" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormPersonDataDefinitions" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormPersonDataDefinitions",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormPersonDataValues",
                schema: "tenant");
        }
    }
}
