using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DispatchOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // El validador de N exige DML para mt_app en toda tabla de messaging. El outbox debe ser privado.
            migrationBuilder.Sql("""CREATE SCHEMA dispatch; REVOKE ALL ON SCHEMA dispatch FROM PUBLIC, mt_app;""");
            migrationBuilder.CreateTable(
                name: "dispatch_owner", schema: "dispatch",
                columns: t => new
                {
                    origin = t.Column<string>(nullable: false),
                    lineage_id = t.Column<Guid>(nullable: false, defaultValueSql: "gen_random_uuid()"),
                    generation = t.Column<long>(nullable: false, defaultValue: 0L)
                },
                constraints: t => t.PrimaryKey("pk_dispatch_owner", x => x.origin));

            migrationBuilder.CreateTable(
                name: "dispatch_events", schema: "dispatch",
                columns: t => new
                {
                    event_id = t.Column<Guid>(nullable: false),
                    origin = t.Column<string>(nullable: false),
                    effect_key = t.Column<Guid>(nullable: false),
                    revision = t.Column<int>(nullable: false),
                    contract = t.Column<string>(nullable: false),
                    contract_version = t.Column<int>(nullable: false),
                    queue = t.Column<string>(nullable: false),
                    payload = t.Column<byte[]>(nullable: false),
                    tenant_id = t.Column<Guid>(nullable: true),
                    fairness_key = t.Column<Guid>(nullable: false, computedColumnSql: "coalesce(tenant_id, '00000000-0000-0000-0000-000000000000'::uuid)", stored: true),
                    inserted_at = t.Column<DateTimeOffset>(nullable: false, defaultValueSql: "clock_timestamp()"),
                    delivery_at = t.Column<DateTimeOffset>(nullable: true),
                    retry_at = t.Column<DateTimeOffset>(nullable: true),
                    attempts = t.Column<int>(nullable: false, defaultValue: 0),
                    published_at = t.Column<DateTimeOffset>(nullable: true),
                    published_by = t.Column<long>(nullable: true),
                    last_error = t.Column<string>(nullable: true),
                    quarantined = t.Column<bool>(nullable: false, defaultValue: false)
                },
                constraints: t =>
                {
                    t.PrimaryKey("pk_dispatch_events", x => x.event_id);
                    t.ForeignKey("fk_dispatch_events_owner", x => x.origin, principalSchema: "dispatch", principalTable: "dispatch_owner", principalColumn: "origin");
                    t.UniqueConstraint("uq_dispatch_effect_revision", x => new { x.origin, x.effect_key, x.revision });
                    t.CheckConstraint("ck_dispatch_version", "revision > 0 AND contract_version > 0 AND attempts >= 0");
                    t.CheckConstraint("ck_dispatch_scope", "tenant_id IS NULL OR tenant_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    t.CheckConstraint("ck_dispatch_publication", "(published_at IS NULL) = (published_by IS NULL) AND (published_at IS NULL OR NOT quarantined) AND (retry_at IS NULL OR (published_at IS NULL AND NOT quarantined))");
                });
            migrationBuilder.Sql("""CREATE INDEX ix_dispatch_fresh ON dispatch.dispatch_events (origin, fairness_key, inserted_at, event_id) WHERE published_at IS NULL AND NOT quarantined AND retry_at IS NULL;""");
            migrationBuilder.Sql("""CREATE INDEX ix_dispatch_retry ON dispatch.dispatch_events (origin, retry_at, fairness_key, event_id) WHERE published_at IS NULL AND NOT quarantined AND retry_at IS NOT NULL;""");
            migrationBuilder.CreateTable(
                name: "dispatch_effects", schema: "dispatch",
                columns: t => new
                {
                    origin = t.Column<string>(nullable: false),
                    effect_key = t.Column<Guid>(nullable: false),
                    revision = t.Column<int>(nullable: false),
                    tenant_id = t.Column<Guid>(nullable: true),
                    status = t.Column<string>(nullable: false, defaultValue: "ready"),
                    attempts = t.Column<int>(nullable: false, defaultValue: 0),
                    attempt_token = t.Column<Guid>(nullable: true),
                    lease_expires_at = t.Column<DateTimeOffset>(nullable: true),
                    not_before = t.Column<DateTimeOffset>(nullable: true),
                    first_unknown_at = t.Column<DateTimeOffset>(nullable: true),
                    resolved_at = t.Column<DateTimeOffset>(nullable: true)
                },
                constraints: t =>
                {
                    t.PrimaryKey("pk_dispatch_effects", x => new { x.origin, x.effect_key, x.revision });
                    t.ForeignKey("fk_dispatch_effects_owner", x => x.origin, principalSchema: "dispatch", principalTable: "dispatch_owner", principalColumn: "origin");
                    t.CheckConstraint("ck_effect_state", "status IN ('ready','sending','done','review','failed') AND revision > 0 AND attempts >= 0");
                    t.CheckConstraint("ck_effect_lease", "(status = 'sending') = (attempt_token IS NOT NULL) AND (attempt_token IS NULL) = (lease_expires_at IS NULL)");
                    t.CheckConstraint("ck_effect_resolution", "(status IN ('done','failed')) = (resolved_at IS NOT NULL)");
                });
            migrationBuilder.Sql("""REVOKE ALL ON dispatch.dispatch_owner, dispatch.dispatch_events, dispatch.dispatch_effects FROM PUBLIC, mt_app;""");
            migrationBuilder.Sql("""CREATE FUNCTION dispatch.signal_dispatch() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$ BEGIN IF EXISTS (SELECT FROM inserted) THEN PERFORM pg_notify('dispatch_ready',''); END IF; RETURN NULL; END $$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION dispatch.signal_dispatch() FROM PUBLIC, mt_app;""");
            migrationBuilder.Sql("""CREATE TRIGGER dispatch_inserted AFTER INSERT ON dispatch.dispatch_events REFERENCING NEW TABLE AS inserted FOR EACH STATEMENT EXECUTE FUNCTION dispatch.signal_dispatch();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE dispatch.dispatch_owner, dispatch.dispatch_events, dispatch.dispatch_effects IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM dispatch.dispatch_events) OR EXISTS (SELECT FROM dispatch.dispatch_effects) OR EXISTS (SELECT FROM dispatch.dispatch_owner) THEN RAISE EXCEPTION 'Cannot drop dispatch history or ownership'; END IF; END $$;""");
            migrationBuilder.DropTable(name: "dispatch_effects", schema: "dispatch");
            migrationBuilder.DropTable(name: "dispatch_events", schema: "dispatch");
            migrationBuilder.DropTable(name: "dispatch_owner", schema: "dispatch");
            migrationBuilder.Sql("""DROP FUNCTION dispatch.signal_dispatch(); DROP SCHEMA dispatch RESTRICT;""");
        }
    }
}
