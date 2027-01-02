using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El historial de avisos de cada persona en su organización, con su búsqueda. La función dice dónde hay vencidas: con RLS
    /// forzada, la limpieza no las vería sin una organización. Volver atrás con novedades guardadas se niega.
    /// </summary>
    public partial class NoticeHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.CreateTable(
                name: "NoticeEntries",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MembershipPeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    OccurrenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "text", nullable: false),
                    SubjectLabel = table.Column<string>(type: "text", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReadAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SavedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeEntries", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeEntries_ExpiresAtUtc",
                schema: "tenant",
                table: "NoticeEntries",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NoticeEntries_TenantId_MembershipPeriodId_Kind_OccurrenceId",
                schema: "tenant",
                table: "NoticeEntries",
                columns: new[] { "TenantId", "MembershipPeriodId", "Kind", "OccurrenceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NoticeEntries_TenantId_MembershipPeriodId_OccurredAtUtc_Id",
                schema: "tenant",
                table: "NoticeEntries",
                columns: new[] { "TenantId", "MembershipPeriodId", "OccurredAtUtc", "Id" });

            migrationBuilder.EnableTenantRls("tenant", "NoticeEntries");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON tenant."NoticeEntries" TO mt_app;""");
            migrationBuilder.Sql("""CREATE INDEX "IX_NoticeEntries_Search_Label" ON tenant."NoticeEntries" USING gin (public.f_unaccent(lower("Label")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_NoticeEntries_Search_SubjectLabel" ON tenant."NoticeEntries" USING gin (public.f_unaccent(lower("SubjectLabel")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_expired_notices(through_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT entry."TenantId" FROM tenant."NoticeEntries" entry WHERE entry."ExpiresAtUtc" <= through_utc ORDER BY entry."TenantId" $function$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.list_organizations_with_expired_notices(timestamp with time zone) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_expired_notices(timestamp with time zone) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."NoticeEntries" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."NoticeEntries" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."NoticeEntries") THEN RAISE EXCEPTION 'Cannot remove notice history with saved entries'; END IF; END $$;""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.list_organizations_with_expired_notices(timestamp with time zone);""");
            migrationBuilder.DropTable(
                name: "NoticeEntries",
                schema: "tenant");
        }
    }
}
