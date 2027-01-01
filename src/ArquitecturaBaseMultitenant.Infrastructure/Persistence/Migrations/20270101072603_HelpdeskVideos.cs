using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskVideos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<int>(
                name: "VideoGrantsPerHour",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "integer",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<int>(
                name: "VideoMaxBytes",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "integer",
                nullable: false,
                defaultValue: 104857600);

            migrationBuilder.AddColumn<int>(
                name: "VideoMaxDurationSeconds",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "integer",
                nullable: false,
                defaultValue: 300);

            migrationBuilder.CreateTable(
                name: "HelpdeskVideoGrants",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChainId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ByteLength = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    Consumed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskVideoGrants", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HelpdeskVideoGrants_Transfer", "NOT \"Consumed\" OR \"CompletedFileId\" IS NULL");
                    table.CheckConstraint("CK_HelpdeskVideoGrants_Window", "(\"ByteLength\" > 0 AND \"Revision\" >= 0 AND \"ExpiresAtUtc\" > \"CreatedAtUtc\")");
                    table.ForeignKey(
                        name: "FK_HelpdeskVideoGrants_StoredFiles_TenantId_CompletedFileId",
                        columns: x => new { x.TenantId, x.CompletedFileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HelpdeskVideoGrants_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskVideoBlocks",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false),
                    Length = table.Column<int>(type: "integer", nullable: false),
                    BlockKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskVideoBlocks", x => new { x.TenantId, x.GrantId, x.Index });
                    table.CheckConstraint("CK_HelpdeskVideoBlocks_Part", "(\"Index\" >= 0 AND \"Length\" > 0)");
                    table.ForeignKey(
                        name: "FK_HelpdeskVideoBlocks_HelpdeskVideoGrants_TenantId_GrantId",
                        columns: x => new { x.TenantId, x.GrantId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskVideoGrants",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""ALTER TABLE platform."HelpdeskSettings" ADD CONSTRAINT "CK_HelpdeskSettings_Video" CHECK ("VideoMaxBytes" BETWEEN 1048576 AND 104857600 AND "VideoMaxBytes" % 1048576 = 0 AND "VideoMaxDurationSeconds" BETWEEN 60 AND 600 AND "VideoMaxDurationSeconds" % 60 = 0 AND "VideoGrantsPerHour" BETWEEN 1 AND 100) NOT VALID;""");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskVideoGrants_ExpiresAtUtc_TenantId",
                schema: "tenant",
                table: "HelpdeskVideoGrants",
                columns: new[] { "ExpiresAtUtc", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskVideoGrants_TenantId_ChainId_Revision",
                schema: "tenant",
                table: "HelpdeskVideoGrants",
                columns: new[] { "TenantId", "ChainId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskVideoGrants_TenantId_CompletedFileId",
                schema: "tenant",
                table: "HelpdeskVideoGrants",
                columns: new[] { "TenantId", "CompletedFileId" },
                unique: true,
                filter: "\"CompletedFileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskVideoGrants_TenantId_ExpiresAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskVideoGrants",
                columns: new[] { "TenantId", "ExpiresAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskVideoGrants_TenantId_UserId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskVideoGrants",
                columns: new[] { "TenantId", "UserId", "CreatedAtUtc", "Id" });
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskVideoGrants");
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskVideoBlocks");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."HelpdeskVideoGrants" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."HelpdeskVideoBlocks" TO mt_app;""");
            // El barrido descubre solo organizaciones con temporales vencidos. Los borra dentro del ámbito correspondiente.
            migrationBuilder.Sql("""CREATE POLICY helpdesk_video_discovery ON tenant."HelpdeskVideoGrants" FOR SELECT TO mt_owner USING ("ExpiresAtUtc" <= CURRENT_TIMESTAMP); CREATE FUNCTION tenant.helpdesk_video_expired_organizations(before_utc timestamptz, after_tenant uuid, max_tenants integer) RETURNS TABLE ("TenantId" uuid) LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT g."TenantId" FROM tenant."HelpdeskVideoGrants" AS g WHERE g."TenantId" > after_tenant AND g."ExpiresAtUtc" <= before_utc GROUP BY g."TenantId" ORDER BY g."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$; REVOKE ALL ON FUNCTION tenant.helpdesk_video_expired_organizations(timestamptz,uuid,integer) FROM PUBLIC; GRANT EXECUTE ON FUNCTION tenant.helpdesk_video_expired_organizations(timestamptz,uuid,integer) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."HelpdeskVideoBlocks", tenant."HelpdeskVideoGrants", platform."HelpdeskSettings" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskVideoGrants" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."HelpdeskVideoGrants") OR EXISTS (SELECT FROM platform."HelpdeskSettings" WHERE "VideoMaxBytes" <> 104857600 OR "VideoMaxDurationSeconds" <> 300 OR "VideoGrantsPerHour" <> 10) THEN RAISE EXCEPTION 'Cannot remove helpdesk video data'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskVideoGrants" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.helpdesk_video_expired_organizations(timestamptz,uuid,integer);");
            migrationBuilder.DropTable(
                name: "HelpdeskVideoBlocks",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "HelpdeskVideoGrants",
                schema: "tenant");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HelpdeskSettings_Video",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "VideoGrantsPerHour",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "VideoMaxBytes",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "VideoMaxDurationSeconds",
                schema: "platform",
                table: "HelpdeskSettings");
        }
    }
}
