using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchWorkSignalIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_dispatch_work_signal;""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY ix_dispatch_work_signal ON dispatch.dispatch_events (origin, queue, dispatch.work_id(contract, payload)) WHERE NOT quarantined AND contract IN ('assistant.execute-turn','forms.execute-publication');""", suppressTransaction: true);
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // El rol de aplicación puede preguntar por una señal, sin permisos de lectura sobre el transporte.
            migrationBuilder.Sql("CREATE FUNCTION messaging.has_work_signal(family text, work uuid) RETURNS boolean " +
                "LANGUAGE sql STABLE STRICT SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "SELECT EXISTS ( " +
                "SELECT FROM dispatch.routes r " +
                "JOIN dispatch.dispatch_events e ON e.origin=r.origin AND e.queue=r.family " +
                "LEFT JOIN dispatch.dispatch_effects f ON f.origin=e.origin AND f.effect_key=e.effect_key AND f.revision=e.revision " +
                "WHERE r.family=$1 AND NOT e.quarantined " +
                "AND e.contract IN ('assistant.execute-turn','forms.execute-publication') " +
                "AND dispatch.work_id(e.contract,e.payload)=$2 " +
                "AND (f.status IS NULL OR f.status='ready' " +
                "OR (f.status='sending' AND f.lease_expires_at>statement_timestamp()))) " +
                "$$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION messaging.has_work_signal(text, uuid) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.has_work_signal(text, uuid) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_dispatch_work_signal;""", suppressTransaction: true);
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""DROP FUNCTION messaging.has_work_signal(text, uuid);""");
        }
    }
}
