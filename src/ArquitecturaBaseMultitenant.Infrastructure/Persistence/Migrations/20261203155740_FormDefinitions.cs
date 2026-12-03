using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Formularios, E14 (§3 de la spec): definiciones, estados operativos, versiones selladas, publicaciones y respuestas en
    /// <c>tenant</c> con RLS y <c>GRANT</c> a <c>mt_app</c>, el índice GIN trigram de búsqueda por nombre y las dos tablas técnicas
    /// globales de descubrimiento y tope de consultas a Meta en <c>platform</c>.
    /// </summary>
    public partial class FormDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "FormDefinitions",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Prefix = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Audience = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Draft = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormDefinitions", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormMetaCallCounters",
                schema: "platform",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MinuteUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormMetaCallCounters", x => new { x.TenantId, x.MinuteUtc });
                });

            migrationBuilder.CreateTable(
                name: "FormPublicationWorks",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Culture = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Status = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextCheckAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormPublicationWorks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FormVersions",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Audience = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Questions = table.Column<string>(type: "jsonb", nullable: false),
                    Titles = table.Column<string>(type: "jsonb", nullable: true),
                    SubmitLabel = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormVersions", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_FormVersions_TenantId_DefinitionId_Id", x => new { x.TenantId, x.DefinitionId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormVersions_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormVersions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormDefinitionStates",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActiveVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PrefixLockedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastRecordNumber = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormDefinitionStates", x => new { x.TenantId, x.DefinitionId });
                    table.ForeignKey(
                        name: "FK_FormDefinitionStates_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormDefinitionStates_FormVersions_TenantId_DefinitionId_Act~",
                        columns: x => new { x.TenantId, x.DefinitionId, x.ActiveVersionId },
                        principalSchema: "tenant",
                        principalTable: "FormVersions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormDefinitionStates_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormPublications",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Issues = table.Column<string>(type: "jsonb", nullable: true),
                    FlowName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormPublications", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormPublications_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormPublications_FormVersions_TenantId_DefinitionId_Version~",
                        columns: x => new { x.TenantId, x.DefinitionId, x.VersionId },
                        principalSchema: "tenant",
                        principalTable: "FormVersions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormPublications_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormRecords",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Channel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RespondentKind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RespondentUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RespondentContactId = table.Column<Guid>(type: "uuid", nullable: true),
                    RespondentCompanyIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRecords", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FormRecords_Respondent", "(\"RespondentKind\" = 'Member' AND \"RespondentContactId\" IS NULL) OR (\"RespondentKind\" = 'Contact' AND \"RespondentUserId\" IS NULL AND \"RespondentContactId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_FormRecords_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecords_FormVersions_TenantId_DefinitionId_VersionId",
                        columns: x => new { x.TenantId, x.DefinitionId, x.VersionId },
                        principalSchema: "tenant",
                        principalTable: "FormVersions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecords_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormRecordValues",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    FieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<short>(type: "smallint", nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TextValue = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    NumberValue = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                    DateValue = table.Column<DateOnly>(type: "date", nullable: true),
                    BoolValue = table.Column<bool>(type: "boolean", nullable: true),
                    ChoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChoiceLabel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChoiceCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ChoiceDetail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ChoiceValue = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ChoiceFields = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRecordValues", x => new { x.TenantId, x.RecordId, x.FieldId, x.Position });
                    table.CheckConstraint("CK_FormRecordValues_SingleValue", "num_nonnulls(\"TextValue\", \"NumberValue\", \"DateValue\", \"BoolValue\", \"ChoiceId\") = 1 AND (\"NumberValue\" IS NULL OR \"NumberValue\" <> 'NaN') AND ((\"ChoiceId\" IS NOT NULL) = (\"ChoiceLabel\" IS NOT NULL)) AND (\"ChoiceId\" IS NOT NULL OR (\"CatalogId\" IS NULL AND \"ChoiceCode\" IS NULL AND \"ChoiceDetail\" IS NULL AND \"ChoiceValue\" IS NULL AND \"ChoiceFields\" IS NULL)) AND \"Position\" >= 0 AND (\"Type\" = 'MultiChoice' OR \"Position\" = 0)");
                    table.ForeignKey(
                        name: "FK_FormRecordValues_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormRecordValues_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormDefinitions_TenantId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "FormDefinitions",
                columns: new[] { "TenantId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormDefinitions_TenantId_ModifiedAtUtc_Id",
                schema: "tenant",
                table: "FormDefinitions",
                columns: new[] { "TenantId", "ModifiedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormDefinitions_TenantId_Name_Id",
                schema: "tenant",
                table: "FormDefinitions",
                columns: new[] { "TenantId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormDefinitions_TenantId_Prefix",
                schema: "tenant",
                table: "FormDefinitions",
                columns: new[] { "TenantId", "Prefix" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormDefinitionStates_TenantId_DefinitionId_ActiveVersionId",
                schema: "tenant",
                table: "FormDefinitionStates",
                columns: new[] { "TenantId", "DefinitionId", "ActiveVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPublications_TenantId_DefinitionId_Open",
                schema: "tenant",
                table: "FormPublications",
                columns: new[] { "TenantId", "DefinitionId" },
                unique: true,
                filter: "\"State\" NOT IN ('Published', 'Failed')");

            migrationBuilder.CreateIndex(
                name: "IX_FormPublications_TenantId_DefinitionId_RequestedAtUtc_Id",
                schema: "tenant",
                table: "FormPublications",
                columns: new[] { "TenantId", "DefinitionId", "RequestedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPublications_TenantId_DefinitionId_VersionId",
                schema: "tenant",
                table: "FormPublications",
                columns: new[] { "TenantId", "DefinitionId", "VersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPublications_TenantId_VersionId",
                schema: "tenant",
                table: "FormPublications",
                columns: new[] { "TenantId", "VersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormPublicationWorks_Open",
                schema: "platform",
                table: "FormPublicationWorks",
                columns: new[] { "NextCheckAtUtc", "Id" },
                filter: "\"Status\" = 'Pending' OR \"Status\" = 'Running'");

            migrationBuilder.CreateIndex(
                name: "IX_FormPublicationWorks_Status_NextCheckAtUtc_LeaseExpiresAtUt~",
                schema: "platform",
                table: "FormPublicationWorks",
                columns: new[] { "Status", "NextCheckAtUtc", "LeaseExpiresAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPublicationWorks_TenantId_Id",
                schema: "platform",
                table: "FormPublicationWorks",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormRecords_TenantId_DefinitionId_Number",
                schema: "tenant",
                table: "FormRecords",
                columns: new[] { "TenantId", "DefinitionId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormRecords_TenantId_DefinitionId_VersionId",
                schema: "tenant",
                table: "FormRecords",
                columns: new[] { "TenantId", "DefinitionId", "VersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormRecords_TenantId_RespondentUserId",
                schema: "tenant",
                table: "FormRecords",
                columns: new[] { "TenantId", "RespondentUserId" },
                filter: "\"RespondentUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormRecords_TenantId_SourceKey",
                schema: "tenant",
                table: "FormRecords",
                columns: new[] { "TenantId", "SourceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordValues_TenantId_CatalogId_ChoiceId",
                schema: "tenant",
                table: "FormRecordValues",
                columns: new[] { "TenantId", "CatalogId", "ChoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormVersions_TenantId_DefinitionId_Number",
                schema: "tenant",
                table: "FormVersions",
                columns: new[] { "TenantId", "DefinitionId", "Number" },
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "FormDefinitions");
            migrationBuilder.EnableTenantRls("tenant", "FormDefinitionStates");
            migrationBuilder.EnableTenantRls("tenant", "FormVersions");
            migrationBuilder.EnableTenantRls("tenant", "FormPublications");
            migrationBuilder.EnableTenantRls("tenant", "FormRecords");
            migrationBuilder.EnableTenantRls("tenant", "FormRecordValues");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"FormDefinitions\", tenant.\"FormDefinitionStates\", tenant.\"FormVersions\", tenant.\"FormPublications\", tenant.\"FormRecords\", tenant.\"FormRecordValues\", platform.\"FormPublicationWorks\", platform.\"FormMetaCallCounters\" TO mt_app;");

            // Búsqueda sin acentos por el nombre del formulario en el listado y en «Lo usan» (paginado-y-busqueda).
            migrationBuilder.Sql("CREATE INDEX \"IX_FormDefinitions_Search_Name\" ON tenant.\"FormDefinitions\" USING gin (public.f_unaccent(lower(\"Name\")) public.gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Si existe un formulario (del que cuelgan versiones, publicaciones y respuestas por FK), se niega antes de cualquier DDL.
            migrationBuilder.Sql("LOCK TABLE tenant.\"FormDefinitions\", tenant.\"FormDefinitionStates\", tenant.\"FormVersions\", tenant.\"FormPublications\", tenant.\"FormRecords\", tenant.\"FormRecordValues\" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant.\"FormDefinitions\" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant.\"FormDefinitions\") THEN RAISE EXCEPTION 'A form definition cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant.\"FormDefinitions\" FORCE ROW LEVEL SECURITY;");

            migrationBuilder.DropTable(
                name: "FormDefinitionStates",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormMetaCallCounters",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "FormPublications",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormPublicationWorks",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "FormRecordValues",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormRecords",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormVersions",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormDefinitions",
                schema: "tenant");
        }
    }
}
