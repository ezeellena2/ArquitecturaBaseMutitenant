using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UnansweredTopics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "FormMissingTopics",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Topic = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    TopicKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Questions = table.Column<int>(type: "integer", nullable: false),
                    People = table.Column<int>(type: "integer", nullable: false),
                    LastAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DismissedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DismissedBySort = table.Column<string>(type: "character varying(201)", maxLength: 201, nullable: true),
                    DismissedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormMissingTopics", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormMissingTopics_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WhatsAppUnansweredTopics",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Topic = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    TopicKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Questions = table.Column<int>(type: "integer", nullable: false),
                    People = table.Column<int>(type: "integer", nullable: false),
                    LastAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DismissedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DismissedBySort = table.Column<string>(type: "character varying(201)", maxLength: 201, nullable: true),
                    DismissedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppUnansweredTopics", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppUnansweredTopics_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormMissingTopicReporters",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<Guid>(type: "uuid", nullable: false),
                    Digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormMissingTopicReporters", x => new { x.TenantId, x.TopicId, x.Digest });
                    table.ForeignKey(
                        name: "FK_FormMissingTopicReporters_FormMissingTopics_TenantId_TopicId",
                        columns: x => new { x.TenantId, x.TopicId },
                        principalSchema: "tenant",
                        principalTable: "FormMissingTopics",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WhatsAppUnansweredTopicReporters",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopicId = table.Column<Guid>(type: "uuid", nullable: false),
                    Digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppUnansweredTopicReporters", x => new { x.TenantId, x.TopicId, x.Digest });
                    table.ForeignKey(
                        name: "FK_WhatsAppUnansweredTopicReporters_WhatsAppUnansweredTopics_T~",
                        columns: x => new { x.TenantId, x.TopicId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppUnansweredTopics",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_Description_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "Description", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_DismissedAtUtc_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "DismissedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_DismissedBySort_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "DismissedBySort", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_DismissedByUserId_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "DismissedByUserId", "Id" },
                filter: "\"DismissedByUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_LastAtUtc_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "LastAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_People_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "People", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_Questions_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "Questions", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_ReviewedByUserId_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "ReviewedByUserId", "Id" },
                filter: "\"ReviewedByUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_State_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "State", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_Topic_Id",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "Topic", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormMissingTopics_TenantId_TopicKey",
                schema: "tenant",
                table: "FormMissingTopics",
                columns: new[] { "TenantId", "TopicKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_Description_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "Description", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_DismissedAtUtc_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "DismissedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_DismissedBySort_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "DismissedBySort", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_DismissedByUserId_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "DismissedByUserId", "Id" },
                filter: "\"DismissedByUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_LastAtUtc_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "LastAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_People_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "People", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_Questions_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "Questions", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_ReviewedByUserId_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "ReviewedByUserId", "Id" },
                filter: "\"ReviewedByUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_State_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "State", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_Topic_Id",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "Topic", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppUnansweredTopics_TenantId_TopicKey",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                columns: new[] { "TenantId", "TopicKey" },
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "FormMissingTopics");
            migrationBuilder.EnableTenantRls("tenant", "FormMissingTopicReporters");
            migrationBuilder.EnableTenantRls("tenant", "WhatsAppUnansweredTopics");
            migrationBuilder.EnableTenantRls("tenant", "WhatsAppUnansweredTopicReporters");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormMissingTopics", tenant."WhatsAppUnansweredTopics" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE tenant."FormMissingTopicReporters", tenant."WhatsAppUnansweredTopicReporters" TO mt_app;""");
            migrationBuilder.Sql("""CREATE INDEX "IX_FormMissingTopics_Search_Topic" ON tenant."FormMissingTopics" USING gin (public.f_unaccent(lower("Topic")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_WhatsAppUnansweredTopics_Search_Topic" ON tenant."WhatsAppUnansweredTopics" USING gin (public.f_unaccent(lower("Topic")) public.gin_trgm_ops);""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormMissingTopics", tenant."FormMissingTopicReporters", tenant."WhatsAppUnansweredTopics", tenant."WhatsAppUnansweredTopicReporters" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormMissingTopics" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppUnansweredTopics" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormMissingTopics") OR EXISTS (SELECT 1 FROM tenant."WhatsAppUnansweredTopics") THEN RAISE EXCEPTION 'UnansweredTopics cannot be reverted with saved topics'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormMissingTopics" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppUnansweredTopics" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropTable(
                name: "FormMissingTopicReporters",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "WhatsAppUnansweredTopicReporters",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormMissingTopics",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "WhatsAppUnansweredTopics",
                schema: "tenant");
        }
    }
}
