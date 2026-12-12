using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<Guid>(
                name: "SourceTemplateId",
                schema: "tenant",
                table: "FormDefinitions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceTemplateVersion",
                schema: "tenant",
                table: "FormDefinitions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FormTemplateCategories",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormTemplateCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FormTemplates",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Draft = table.Column<string>(type: "jsonb", nullable: false),
                    PublishedVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastPublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    HasUnpublishedChanges = table.Column<bool>(type: "boolean", nullable: false),
                    RetiredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RetiredByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RetirementReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FormTemplates_FormTemplateCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "platform",
                        principalTable: "FormTemplateCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormTemplateUsages",
                schema: "platform",
                columns: table => new
                {
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsedByCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormTemplateUsages", x => x.TemplateId);
                    table.ForeignKey(
                        name: "FK_FormTemplateUsages_FormTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalSchema: "platform",
                        principalTable: "FormTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormTemplateVersions",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormTemplateVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FormTemplateVersions_FormTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalSchema: "platform",
                        principalTable: "FormTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplateCategories_Position_Id",
                schema: "platform",
                table: "FormTemplateCategories",
                columns: new[] { "Position", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplates_CategoryId",
                schema: "platform",
                table: "FormTemplates",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplates_LastPublishedAtUtc_Id",
                schema: "platform",
                table: "FormTemplates",
                columns: new[] { "LastPublishedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplates_Name_Id",
                schema: "platform",
                table: "FormTemplates",
                columns: new[] { "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplates_State_Id",
                schema: "platform",
                table: "FormTemplates",
                columns: new[] { "State", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplateVersions_TemplateId_Number",
                schema: "platform",
                table: "FormTemplateVersions",
                columns: new[] { "TemplateId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormTemplateVersions_TemplateId_PublishedAtUtc_Id",
                schema: "platform",
                table: "FormTemplateVersions",
                columns: new[] { "TemplateId", "PublishedAtUtc", "Id" });

            // El índice de las columnas de origen se construye en FormTemplateSourceIndex sobre FormDefinitions ya existente.
            migrationBuilder.Sql("""ALTER TABLE platform."FormTemplateCategories" ADD CONSTRAINT "AK_FormTemplateCategories_Position" UNIQUE ("Position") DEFERRABLE INITIALLY DEFERRED;""");
            migrationBuilder.Sql("""CREATE INDEX "IX_FormTemplateCategories_Search_Name" ON platform."FormTemplateCategories" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_FormTemplates_Search_Name" ON platform."FormTemplates" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_FormTemplateVersions_Search_Name" ON platform."FormTemplateVersions" USING gin (public.f_unaccent(lower("Name")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."FormTemplateCategories", platform."FormTemplates", platform."FormTemplateUsages" TO mt_app;""");
            migrationBuilder.PreventUpdateDelete("platform", "FormTemplateVersions");
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE platform."FormTemplateVersions" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", platform."FormTemplateCategories", platform."FormTemplates", platform."FormTemplateVersions", platform."FormTemplateUsages" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."FormTemplateCategories") OR EXISTS (SELECT 1 FROM platform."FormTemplates") OR EXISTS (SELECT 1 FROM platform."FormTemplateVersions") OR EXISTS (SELECT 1 FROM platform."FormTemplateUsages") OR EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "SourceTemplateId" IS NOT NULL OR "SourceTemplateVersion" IS NOT NULL) THEN RAISE EXCEPTION 'FormTemplates cannot be reverted with saved template data or provenance'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormTemplateUsages",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "FormTemplateVersions",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "FormTemplates",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "FormTemplateCategories",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "SourceTemplateId",
                schema: "tenant",
                table: "FormDefinitions");

            migrationBuilder.DropColumn(
                name: "SourceTemplateVersion",
                schema: "tenant",
                table: "FormDefinitions");
        }
    }
}
