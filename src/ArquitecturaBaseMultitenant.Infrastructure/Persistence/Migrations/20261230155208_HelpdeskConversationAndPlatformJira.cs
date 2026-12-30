using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskConversationAndPlatformJira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "ConfirmationDays",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<Guid>(
                name: "ConfirmedResolution",
                schema: "tenant",
                table: "HelpdeskRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ConversationRevision",
                schema: "tenant",
                table: "HelpdeskRequests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "Episode",
                schema: "tenant",
                table: "HelpdeskRequests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "Resolution",
                schema: "tenant",
                table: "HelpdeskRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SeenRevision",
                schema: "tenant",
                table: "HelpdeskParticipants",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "HelpdeskFacts",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Episode = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    SourceId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    WithdrawnAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskFacts", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HelpdeskFacts_Revision", "\"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_HelpdeskFacts_HelpdeskRequests_TenantId_RequestId",
                        columns: x => new { x.TenantId, x.RequestId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskRequests",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskMessages",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuthorPeriodId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromSupport = table.Column<bool>(type: "boolean", nullable: false),
                    FactRevision = table.Column<long>(type: "bigint", nullable: true),
                    CommentId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Resolution = table.Column<Guid>(type: "uuid", nullable: true),
                    RequiresReopening = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EditedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Text = table.Column<string>(type: "text", nullable: true),
                    DeliveryState = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskMessages", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HelpdeskMessages_Author", "(\"AuthorId\" IS NULL) = (\"AuthorPeriodId\" IS NULL) AND (NOT \"FromSupport\" OR \"AuthorId\" IS NULL)");
                    table.CheckConstraint("CK_HelpdeskMessages_Fact", "(\"FromSupport\" = (\"FactRevision\" IS NOT NULL)) AND (NOT \"FromSupport\" OR \"CommentId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_HelpdeskMessages_HelpdeskRequests_TenantId_RequestId",
                        columns: x => new { x.TenantId, x.RequestId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskRequests",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "JiraConnections",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Site = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    AccountEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    ProtectedKey = table.Column<string>(type: "text", nullable: false),
                    LastTestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastTestSucceeded = table.Column<bool>(type: "boolean", nullable: false),
                    ChangedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JiraConnections", x => x.Id);
                    table.CheckConstraint("CK_JiraConnections_Singleton", "\"Id\" = '00000000-0000-0000-0000-000000000021'");
                });

            migrationBuilder.EnableTenantRls("tenant", "HelpdeskFacts");
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskMessages");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."HelpdeskFacts", tenant."HelpdeskMessages" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE platform."JiraConnections" TO mt_app;""");
            migrationBuilder.Sql("""ALTER TABLE platform."HelpdeskSettings" ADD CONSTRAINT "CK_HelpdeskSettings_ConfirmationDays" CHECK ("ConfirmationDays" BETWEEN 1 AND 90) NOT VALID;""");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskFacts_TenantId_RequestId_Revision",
                schema: "tenant",
                table: "HelpdeskFacts",
                columns: new[] { "TenantId", "RequestId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskFacts_TenantId_RequestId_SourceId",
                schema: "tenant",
                table: "HelpdeskFacts",
                columns: new[] { "TenantId", "RequestId", "SourceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskMessages_TenantId_AuthorId_AuthorPeriodId",
                schema: "tenant",
                table: "HelpdeskMessages",
                columns: new[] { "TenantId", "AuthorId", "AuthorPeriodId" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskMessages_TenantId_RequestId_CommentId",
                schema: "tenant",
                table: "HelpdeskMessages",
                columns: new[] { "TenantId", "RequestId", "CommentId" },
                unique: true,
                filter: "\"CommentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskMessages_TenantId_RequestId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskMessages",
                columns: new[] { "TenantId", "RequestId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskMessages_TenantId_RequestId_Resolution",
                schema: "tenant",
                table: "HelpdeskMessages",
                columns: new[] { "TenantId", "RequestId", "Resolution" },
                unique: true,
                filter: "\"Resolution\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."JiraConnections", platform."HelpdeskSettings", tenant."HelpdeskRequests", tenant."HelpdeskParticipants", tenant."HelpdeskFacts", tenant."HelpdeskMessages" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskParticipants" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskMessages" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskFacts" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM platform."JiraConnections") OR EXISTS (SELECT FROM platform."HelpdeskSettings" WHERE "ConfirmationDays" <> 7) OR EXISTS (SELECT FROM tenant."HelpdeskMessages") OR EXISTS (SELECT FROM tenant."HelpdeskFacts") OR EXISTS (SELECT FROM tenant."HelpdeskParticipants" WHERE "SeenRevision" <> 0) OR EXISTS (SELECT FROM tenant."HelpdeskRequests" WHERE "ConversationRevision" <> 0 OR "Resolution" IS NOT NULL OR "ConfirmedResolution" IS NOT NULL OR "Episode" <> '00000000-0000-0000-0000-000000000000') THEN RAISE EXCEPTION 'Cannot remove support conversations or the platform Jira connection'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskFacts" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskMessages" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskParticipants" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "HelpdeskFacts",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "HelpdeskMessages",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "JiraConnections",
                schema: "platform");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HelpdeskSettings_ConfirmationDays",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "ConfirmationDays",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "ConfirmedResolution",
                schema: "tenant",
                table: "HelpdeskRequests");

            migrationBuilder.DropColumn(
                name: "ConversationRevision",
                schema: "tenant",
                table: "HelpdeskRequests");

            migrationBuilder.DropColumn(
                name: "Episode",
                schema: "tenant",
                table: "HelpdeskRequests");

            migrationBuilder.DropColumn(
                name: "Resolution",
                schema: "tenant",
                table: "HelpdeskRequests");

            migrationBuilder.DropColumn(
                name: "SeenRevision",
                schema: "tenant",
                table: "HelpdeskParticipants");
        }
    }
}
