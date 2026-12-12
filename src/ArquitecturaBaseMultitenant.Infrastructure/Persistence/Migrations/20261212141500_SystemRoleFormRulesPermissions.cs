using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SystemRoleFormRulesPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // La actualización entra al alcance de cada organización por la RLS y avanza la generación de sus roles
            // solo cuando agrega un permiso. Las organizaciones nuevas reciben el catálogo mediante SystemRoles.
            migrationBuilder.Sql("""
                DO $upgrade$
                DECLARE
                    tenant_id uuid;
                    changed integer;
                    grants text[] := ARRAY['formrules.manage', 'formapprovals.decide', 'formrecords.correct'];
                    previous_scope text := current_setting('app.tenant_id', true);
                BEGIN
                    FOR tenant_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business'
                    LOOP
                        PERFORM set_config('app.tenant_id', tenant_id::text, true);
                        UPDATE tenant."Roles" AS r
                        SET "Permissions" = r."Permissions" || ARRAY(
                            SELECT grant_code FROM unnest(grants) AS grant_code
                            WHERE NOT (grant_code = ANY(r."Permissions")))
                        WHERE r."TenantId" = tenant_id AND r."IsSystemRole" AND r."Name" = 'TenantAdmin'
                            AND r."Scope" = 'Organization' AND r."CompanyId" IS NULL
                            AND NOT (r."Permissions" @> grants);
                        GET DIAGNOSTICS changed = ROW_COUNT;
                        IF changed > 0 THEN
                            INSERT INTO platform."CacheTagVersions" ("Tag", "Generation")
                            VALUES ('t:' || replace(tenant_id::text, '-', '') || ':roles', 1)
                            ON CONFLICT ("Tag") DO UPDATE
                            SET "Generation" = platform."CacheTagVersions"."Generation" + 1;
                        END IF;
                    END LOOP;
                    PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true);
                END $upgrade$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El alta es aditiva. Se conservan los permisos porque la migración no distingue si ya estaban delegados.
        }
    }
}
