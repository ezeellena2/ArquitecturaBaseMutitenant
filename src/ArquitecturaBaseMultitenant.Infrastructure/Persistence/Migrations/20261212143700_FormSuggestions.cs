using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR 0060 y decisión 123: esta etapa incorpora sus sugerencias antes del primer despliegue.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<Guid>(
                name: "SuggestedByRecordId",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SuggestedByRecordId",
                schema: "tenant",
                table: "FormRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActiveSuggestionSetId",
                schema: "tenant",
                table: "FormDefinitionStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FormSuggestionSets",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Suggestions = table.Column<string>(type: "jsonb", nullable: false),
                    EditorSnapshot = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormSuggestionSets", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_FormSuggestionSets_TenantId_DefinitionId_Id", x => new { x.TenantId, x.DefinitionId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormSuggestionSets_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormSuggestionTargets",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuggestionSetId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuggestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceDefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DestinationDefinitionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormSuggestionTargets", x => new { x.TenantId, x.SuggestionSetId, x.SuggestionId });
                    table.ForeignKey(
                        name: "FK_FormSuggestionTargets_FormSuggestionSets_TenantId_SourceDef~",
                        columns: x => new { x.TenantId, x.SourceDefinitionId, x.SuggestionSetId },
                        principalSchema: "tenant",
                        principalTable: "FormSuggestionSets",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });



            migrationBuilder.CreateIndex(
                name: "IX_FormSuggestionSets_TenantId_DefinitionId_Revision",
                schema: "tenant",
                table: "FormSuggestionSets",
                columns: new[] { "TenantId", "DefinitionId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormSuggestionTargets_TenantId_DestinationDefinitionId_Sugg~",
                schema: "tenant",
                table: "FormSuggestionTargets",
                columns: new[] { "TenantId", "DestinationDefinitionId", "SuggestionSetId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormSuggestionTargets_TenantId_SourceDefinitionId_Suggestio~",
                schema: "tenant",
                table: "FormSuggestionTargets",
                columns: new[] { "TenantId", "SourceDefinitionId", "SuggestionSetId" });

            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" ADD CONSTRAINT "FK_FormDefinitionStates_FormSuggestionSets_TenantId_Definition~" FOREIGN KEY ("TenantId", "DefinitionId", "ActiveSuggestionSetId") REFERENCES tenant."FormSuggestionSets" ("TenantId", "DefinitionId", "Id") ON DELETE RESTRICT NOT VALID;""");

            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" ADD CONSTRAINT "FK_FormRecords_FormRecords_TenantId_SuggestedByRecordId" FOREIGN KEY ("TenantId", "SuggestedByRecordId") REFERENCES tenant."FormRecords" ("TenantId", "Id") ON DELETE RESTRICT NOT VALID;""");

            migrationBuilder.EnableTenantRls("tenant", "FormSuggestionSets");
            migrationBuilder.EnableTenantRls("tenant", "FormSuggestionTargets");
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE tenant."FormSuggestionSets", tenant."FormSuggestionTargets" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitionStates", tenant."FormRecords", tenant."WhatsAppFlowSessions", tenant."FormSuggestionSets", tenant."FormSuggestionTargets" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormSuggestionSets" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormSuggestionTargets" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormSuggestionSets") OR EXISTS (SELECT 1 FROM tenant."FormRecords" WHERE "SuggestedByRecordId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "SuggestedByRecordId" IS NOT NULL) THEN RAISE EXCEPTION 'FormSuggestions cannot be reverted with saved suggestions or origins'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormSuggestionSets" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormSuggestionTargets" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropForeignKey(
                name: "FK_FormDefinitionStates_FormSuggestionSets_TenantId_Definition~",
                schema: "tenant",
                table: "FormDefinitionStates");

            migrationBuilder.DropForeignKey(
                name: "FK_FormRecords_FormRecords_TenantId_SuggestedByRecordId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropTable(
                name: "FormSuggestionTargets",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormSuggestionSets",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "SuggestedByRecordId",
                schema: "tenant",
                table: "WhatsAppFlowSessions");

            migrationBuilder.DropColumn(
                name: "SuggestedByRecordId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "ActiveSuggestionSetId",
                schema: "tenant",
                table: "FormDefinitionStates");
        }
    }
}
