using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Motor común de idempotencia <c>DurableReference</c> en el núcleo (ADR 0077 §3, KAN-457): tablas
    /// <c>tenant."DurableIdempotencyBindings"</c> (con <c>FORCE RLS</c> y <c>prevent_tenant_change</c>) y
    /// <c>platform."PlatformDurableIdempotencyBindings"</c>, más la función <c>SECURITY DEFINER</c> de descubrimiento de alcances
    /// con vínculos vencidos para <c>IdempotencyCleanupJob</c>.
    /// </summary>
    public partial class DurableIdempotencyBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "DurableIdempotencyBindings",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Route = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    BodyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DurableIdempotencyBindings", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_DurableIdempotencyBindings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRls("tenant", "DurableIdempotencyBindings");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"DurableIdempotencyBindings\" TO mt_app;");

            migrationBuilder.CreateTable(
                name: "PlatformDurableIdempotencyBindings",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Route = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    BodyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformDurableIdempotencyBindings", x => x.Id);
                });

            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.\"PlatformDurableIdempotencyBindings\" TO mt_app;");

            migrationBuilder.CreateIndex(
                name: "IX_DurableIdempotencyBindings_CreatedAtUtc",
                schema: "tenant",
                table: "DurableIdempotencyBindings",
                columns: new[] { "CreatedAtUtc", "TenantId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DurableIdempotencyBindings_TenantId_OwnerUserId_Key",
                schema: "tenant",
                table: "DurableIdempotencyBindings",
                columns: new[] { "TenantId", "OwnerUserId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformDurableIdempotencyBindings_CreatedAtUtc",
                schema: "platform",
                table: "PlatformDurableIdempotencyBindings",
                columns: new[] { "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformDurableIdempotencyBindings_OwnerUserId_Key",
                schema: "platform",
                table: "PlatformDurableIdempotencyBindings",
                columns: new[] { "OwnerUserId", "Key" },
                unique: true);

            migrationBuilder.Sql("CREATE POLICY durable_idempotency_cleanup_discovery ON tenant.\"DurableIdempotencyBindings\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_tenants_with_expired_durable_idempotency_bindings(expired_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT b.\"TenantId\" FROM tenant.\"DurableIdempotencyBindings\" b WHERE b.\"CreatedAtUtc\" <= expired_before_utc ORDER BY b.\"TenantId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_tenants_with_expired_durable_idempotency_bindings(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_tenants_with_expired_durable_idempotency_bindings(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("LOCK TABLE tenant.\"DurableIdempotencyBindings\" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant.\"DurableIdempotencyBindings\" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant.\"DurableIdempotencyBindings\") THEN RAISE EXCEPTION 'Confirmed durable idempotency bindings cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant.\"DurableIdempotencyBindings\" FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("LOCK TABLE platform.\"PlatformDurableIdempotencyBindings\" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform.\"PlatformDurableIdempotencyBindings\") THEN RAISE EXCEPTION 'Confirmed platform durable idempotency bindings cannot be represented by the previous schema.'; END IF; END $$;");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_tenants_with_expired_durable_idempotency_bindings(timestamp with time zone);");
            migrationBuilder.Sql("DROP POLICY durable_idempotency_cleanup_discovery ON tenant.\"DurableIdempotencyBindings\";");

            migrationBuilder.DropTable(
                name: "DurableIdempotencyBindings",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "PlatformDurableIdempotencyBindings",
                schema: "platform");
        }
    }
}
