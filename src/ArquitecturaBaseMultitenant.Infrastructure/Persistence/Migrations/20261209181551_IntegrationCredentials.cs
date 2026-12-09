using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "IntegrationCredentials",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Prefix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatorKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationCredentials", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_IntegrationCredentials_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntegrationCredentialRoles",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationCredentialRoles", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_IntegrationCredentialRoles_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "tenant",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationCredentialRoles_IntegrationCredentials_TenantId_~",
                        columns: x => new { x.TenantId, x.CredentialId },
                        principalSchema: "tenant",
                        principalTable: "IntegrationCredentials",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IntegrationCredentialRoles_Roles_TenantId_RoleId",
                        columns: x => new { x.TenantId, x.RoleId },
                        principalSchema: "tenant",
                        principalTable: "Roles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IntegrationCredentialSecrets",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Prefix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false, collation: "C"),
                    Hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastUsedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationCredentialSecrets", x => x.Id);
                    table.CheckConstraint("CK_IntegrationCredentialSecrets_HashLength", "octet_length(\"Hash\") = 32");
                    table.ForeignKey(
                        name: "FK_IntegrationCredentialSecrets_IntegrationCredentials_TenantI~",
                        columns: x => new { x.TenantId, x.CredentialId },
                        principalSchema: "tenant",
                        principalTable: "IntegrationCredentials",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentialRoles_TenantId_CompanyId",
                schema: "tenant",
                table: "IntegrationCredentialRoles",
                columns: new[] { "TenantId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentialRoles_TenantId_CredentialId_RoleId_Com~",
                schema: "tenant",
                table: "IntegrationCredentialRoles",
                columns: new[] { "TenantId", "CredentialId", "RoleId", "CompanyId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentialRoles_TenantId_RoleId",
                schema: "tenant",
                table: "IntegrationCredentialRoles",
                columns: new[] { "TenantId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentials_TenantId_ExpiresAtUtc_Id",
                schema: "tenant",
                table: "IntegrationCredentials",
                columns: new[] { "TenantId", "ExpiresAtUtc", "Id" },
                filter: "\"RevokedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentials_TenantId_Name_Id",
                schema: "tenant",
                table: "IntegrationCredentials",
                columns: new[] { "TenantId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentials_TenantId_NormalizedName_ExpiresAtUtc",
                schema: "tenant",
                table: "IntegrationCredentials",
                columns: new[] { "TenantId", "NormalizedName", "ExpiresAtUtc" },
                filter: "\"RevokedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentialSecrets_Prefix",
                schema: "identity",
                table: "IntegrationCredentialSecrets",
                column: "Prefix",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationCredentialSecrets_TenantId_CredentialId",
                schema: "identity",
                table: "IntegrationCredentialSecrets",
                columns: new[] { "TenantId", "CredentialId" },
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "IntegrationCredentials");
            migrationBuilder.EnableTenantRls("tenant", "IntegrationCredentialRoles");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON tenant."IntegrationCredentials", tenant."IntegrationCredentialRoles", identity."IntegrationCredentialSecrets" TO mt_app;""");
            migrationBuilder.Sql("""CREATE INDEX "IX_IntegrationCredentials_Search_Name" ON tenant."IntegrationCredentials" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_IntegrationCredentials_Search_Description" ON tenant."IntegrationCredentials" USING gin (public.f_unaccent(lower("Description")) public.gin_trgm_ops);""");

            // Los Dueños ya creados reciben la misma definición inicial que una organización nueva.
            // mt_owner entra a cada alcance y avanza la generación que invalida los permisos de ese rol.
            migrationBuilder.Sql("""DO $upgrade$ DECLARE current_tenant_id uuid; DECLARE changed integer; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR current_tenant_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', current_tenant_id::text, true); UPDATE tenant."Roles" SET "Permissions" = array_append("Permissions", 'integrations.manage') WHERE "TenantId" = current_tenant_id AND "IsSystemRole" AND "Name" = 'TenantAdmin' AND "Scope" = 'Organization' AND "CompanyId" IS NULL AND NOT ('integrations.manage' = ANY("Permissions")); GET DIAGNOSTICS changed = ROW_COUNT; IF changed > 0 THEN INSERT INTO platform."CacheTagVersions" ("Tag", "Generation") VALUES ('t:' || replace(current_tenant_id::text, '-', '') || ':roles', 1) ON CONFLICT ("Tag") DO UPDATE SET "Generation" = platform."CacheTagVersions"."Generation" + 1; END IF; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $upgrade$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."IntegrationCredentials", tenant."IntegrationCredentialRoles", identity."IntegrationCredentialSecrets" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."IntegrationCredentials" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."IntegrationCredentials") THEN RAISE EXCEPTION 'Integration credentials cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."IntegrationCredentials" FORCE ROW LEVEL SECURITY;""");

            // Conserva el permiso aditivo: la fila del rol no guarda la procedencia de cada permiso.
            migrationBuilder.DropTable(
                name: "IntegrationCredentialRoles",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "IntegrationCredentialSecrets",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "IntegrationCredentials",
                schema: "tenant");
        }
    }
}
