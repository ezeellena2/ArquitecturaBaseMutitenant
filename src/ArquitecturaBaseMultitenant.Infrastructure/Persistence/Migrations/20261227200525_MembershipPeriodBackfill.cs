using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Repara solo las diferencias que puede dejar una versión sin períodos, sin levantar la RLS.</summary>
    public partial class MembershipPeriodBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""DO $backfill$ DECLARE organization_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN""" +
                """ FOR organization_id IN SELECT "Id" FROM platform."Tenants" ORDER BY "Id" LOOP""" +
                """ PERFORM set_config('app.tenant_id', organization_id::text, true);""" +
                """ UPDATE tenant."Members" SET "PeriodId" = gen_random_uuid() WHERE "TenantId" = organization_id AND "Status" IN ('Active', 'Inactive') AND "PeriodId" IS NULL;""" +
                """ UPDATE tenant."Members" SET "PeriodId" = NULL WHERE "TenantId" = organization_id AND "Status" NOT IN ('Active', 'Inactive') AND "PeriodId" IS NOT NULL;""" +
                """ END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END; $backfill$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La versión anterior ignora la columna. Se conservan los períodos hasta retirar la columna.
        }
    }
}
