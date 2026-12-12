using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // ADR 0060 y decisión 123: E21 se empieza a usar antes del primer despliegue.
            migrationBuilder.AddColumn<DateTime>(
                name: "CorrectedAtUtc",
                schema: "tenant",
                table: "FormRecords",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CorrectedByUserId",
                schema: "tenant",
                table: "FormRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CorrectionOfRecordId",
                schema: "tenant",
                table: "FormRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrectionReason",
                schema: "tenant",
                table: "FormRecords",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleSetId",
                schema: "tenant",
                table: "FormRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                schema: "tenant",
                table: "FormRecords",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Received");

            migrationBuilder.AddColumn<DateTime>(
                name: "SupersededAtUtc",
                schema: "tenant",
                table: "FormRecords",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidReason",
                schema: "tenant",
                table: "FormRecords",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VoidedAtUtc",
                schema: "tenant",
                table: "FormRecords",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VoidedByUserId",
                schema: "tenant",
                table: "FormRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActivePdfDesignId",
                schema: "tenant",
                table: "FormDefinitionStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActiveRuleSetId",
                schema: "tenant",
                table: "FormDefinitionStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FormApprovalTasks",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SubmitterMayDecide = table.Column<bool>(type: "boolean", nullable: false),
                    RejectReasonRequired = table.Column<bool>(type: "boolean", nullable: false),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormApprovalTasks", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormApprovalTasks_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormApprovalTasks_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormPdfDesigns",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Design = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormPdfDesigns", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_FormPdfDesigns_TenantId_DefinitionId_Id", x => new { x.TenantId, x.DefinitionId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormPdfDesigns_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormRuleSets",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Rules = table.Column<string>(type: "jsonb", nullable: false),
                    Questions = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRuleSets", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_FormRuleSets_TenantId_DefinitionId_Id", x => new { x.TenantId, x.DefinitionId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormRuleSets_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormActionExecutions",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleSetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Event = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<short>(type: "smallint", nullable: false),
                    Kind = table.Column<short>(type: "smallint", nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TraceParent = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    StallNoticedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastRequestKind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    LastRequestedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastRequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormActionExecutions", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormActionExecutions_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormActionExecutions_FormRuleSets_TenantId_DefinitionId_Rul~",
                        columns: x => new { x.TenantId, x.DefinitionId, x.RuleSetId },
                        principalSchema: "tenant",
                        principalTable: "FormRuleSets",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormActionRecipients",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Channel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContactId = table.Column<Guid>(type: "uuid", nullable: true),
                    Address = table.Column<string>(type: "text", nullable: true),
                    RenderedText = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    OutboxMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormActionRecipients", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormActionRecipients_FormActionExecutions_TenantId_Executio~",
                        columns: x => new { x.TenantId, x.ExecutionId },
                        principalSchema: "tenant",
                        principalTable: "FormActionExecutions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormRecordDocuments",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DesignId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Culture = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    LocationAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRecordDocuments", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_FormRecordDocuments_FormActionExecutions_TenantId_Execution~",
                        columns: x => new { x.TenantId, x.ExecutionId },
                        principalSchema: "tenant",
                        principalTable: "FormActionExecutions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecordDocuments_FormPdfDesigns_TenantId_DesignId",
                        columns: x => new { x.TenantId, x.DesignId },
                        principalSchema: "tenant",
                        principalTable: "FormPdfDesigns",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecordDocuments_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormRecordDocuments_StoredFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRls("tenant", "FormApprovalTasks");
            migrationBuilder.EnableTenantRls("tenant", "FormPdfDesigns");
            migrationBuilder.EnableTenantRls("tenant", "FormRuleSets");
            migrationBuilder.EnableTenantRls("tenant", "FormActionExecutions");
            migrationBuilder.EnableTenantRls("tenant", "FormActionRecipients");
            migrationBuilder.EnableTenantRls("tenant", "FormRecordDocuments");
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE tenant."FormRuleSets", tenant."FormPdfDesigns" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE tenant."FormApprovalTasks", tenant."FormActionExecutions", tenant."FormActionRecipients" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, DELETE ON TABLE tenant."FormRecordDocuments" TO mt_app;""");

            // Se invoca solo desde Down, con la transacción y el bloqueo de los índices que va a cambiar el llamador.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.assert_form_workflow_can_roll_back() RETURNS void LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog AS $guard$ BEGIN LOCK TABLE tenant."FormDefinitionStates", tenant."FormRecords", tenant."FormRecordFiles", tenant."FormApprovalTasks", tenant."FormPdfDesigns", tenant."FormRuleSets", tenant."FormActionExecutions", tenant."FormActionRecipients", tenant."FormRecordDocuments" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDefinitionStates" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecords" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecordFiles" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormApprovalTasks" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormPdfDesigns" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRuleSets" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormActionExecutions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormActionRecipients" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecordDocuments" NO FORCE ROW LEVEL SECURITY; IF EXISTS (SELECT 1 FROM tenant."FormDefinitionStates" WHERE "ActivePdfDesignId" IS NOT NULL OR "ActiveRuleSetId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."FormRecords" WHERE "State" <> 'Received' OR "RuleSetId" IS NOT NULL OR "CorrectionOfRecordId" IS NOT NULL OR "CorrectionReason" IS NOT NULL OR "CorrectedByUserId" IS NOT NULL OR "CorrectedAtUtc" IS NOT NULL OR "SupersededAtUtc" IS NOT NULL OR "VoidedByUserId" IS NOT NULL OR "VoidedAtUtc" IS NOT NULL OR "VoidReason" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."FormApprovalTasks") OR EXISTS (SELECT 1 FROM tenant."FormPdfDesigns") OR EXISTS (SELECT 1 FROM tenant."FormRuleSets") OR EXISTS (SELECT 1 FROM tenant."FormActionExecutions") OR EXISTS (SELECT 1 FROM tenant."FormActionRecipients") OR EXISTS (SELECT 1 FROM tenant."FormRecordDocuments") OR EXISTS (SELECT 1 FROM tenant."FormRecords" GROUP BY "TenantId", "DefinitionId", "Number" HAVING count(*) > 1) OR EXISTS (SELECT 1 FROM tenant."FormRecordFiles" GROUP BY "TenantId", "FileId" HAVING count(*) > 1) THEN RAISE EXCEPTION 'FormRules cannot be reverted with saved workflows, record history or shared files'; END IF; ALTER TABLE tenant."FormRecordDocuments" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormActionRecipients" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormActionExecutions" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRuleSets" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormPdfDesigns" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormApprovalTasks" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecordFiles" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecords" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormDefinitionStates" FORCE ROW LEVEL SECURITY; END; $guard$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.assert_form_workflow_can_roll_back() FROM PUBLIC;""");

            migrationBuilder.CreateIndex(
                name: "IX_FormActionExecutions_TenantId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "FormActionExecutions",
                columns: new[] { "TenantId", "CreatedAtUtc", "Id" },
                filter: "\"State\" IN ('Pending', 'InProgress')");

            migrationBuilder.CreateIndex(
                name: "IX_FormActionExecutions_TenantId_DefinitionId_RecordId",
                schema: "tenant",
                table: "FormActionExecutions",
                columns: new[] { "TenantId", "DefinitionId", "RecordId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormActionExecutions_TenantId_DefinitionId_RuleSetId",
                schema: "tenant",
                table: "FormActionExecutions",
                columns: new[] { "TenantId", "DefinitionId", "RuleSetId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormActionExecutions_TenantId_RecordId_Event_RuleId_ActionId",
                schema: "tenant",
                table: "FormActionExecutions",
                columns: new[] { "TenantId", "RecordId", "Event", "RuleId", "ActionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormActionExecutions_TenantId_RecordId_Event_RuleId_Position",
                schema: "tenant",
                table: "FormActionExecutions",
                columns: new[] { "TenantId", "RecordId", "Event", "RuleId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_FormActionRecipients_TenantId_ExecutionId_ContactId",
                schema: "tenant",
                table: "FormActionRecipients",
                columns: new[] { "TenantId", "ExecutionId", "ContactId" },
                unique: true,
                filter: "\"ContactId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormActionRecipients_TenantId_ExecutionId_UserId",
                schema: "tenant",
                table: "FormActionRecipients",
                columns: new[] { "TenantId", "ExecutionId", "UserId" },
                unique: true,
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormActionRecipients_TenantId_UserId",
                schema: "tenant",
                table: "FormActionRecipients",
                columns: new[] { "TenantId", "UserId" },
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormApprovalTasks_OpenRecord",
                schema: "tenant",
                table: "FormApprovalTasks",
                columns: new[] { "TenantId", "RecordId" },
                unique: true,
                filter: "\"State\" = 'Open'");

            migrationBuilder.CreateIndex(
                name: "IX_FormApprovalTasks_TenantId_DefinitionId_RoleId_RequestedAtU~",
                schema: "tenant",
                table: "FormApprovalTasks",
                columns: new[] { "TenantId", "DefinitionId", "RoleId", "RequestedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FormPdfDesigns_TenantId_DefinitionId_Revision",
                schema: "tenant",
                table: "FormPdfDesigns",
                columns: new[] { "TenantId", "DefinitionId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordDocuments_TenantId_DesignId",
                schema: "tenant",
                table: "FormRecordDocuments",
                columns: new[] { "TenantId", "DesignId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordDocuments_TenantId_ExecutionId_Culture",
                schema: "tenant",
                table: "FormRecordDocuments",
                columns: new[] { "TenantId", "ExecutionId", "Culture" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordDocuments_TenantId_FileId",
                schema: "tenant",
                table: "FormRecordDocuments",
                columns: new[] { "TenantId", "FileId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordDocuments_TenantId_LocationAccountId",
                schema: "tenant",
                table: "FormRecordDocuments",
                columns: new[] { "TenantId", "LocationAccountId" },
                filter: "\"LocationAccountId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordDocuments_TenantId_RecordId",
                schema: "tenant",
                table: "FormRecordDocuments",
                columns: new[] { "TenantId", "RecordId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormRuleSets_TenantId_DefinitionId_Revision",
                schema: "tenant",
                table: "FormRuleSets",
                columns: new[] { "TenantId", "DefinitionId", "Revision" },
                unique: true);

            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" ADD CONSTRAINT "FK_FormDefinitionStates_FormPdfDesigns_TenantId_DefinitionId_A~" FOREIGN KEY ("TenantId", "DefinitionId", "ActivePdfDesignId") REFERENCES tenant."FormPdfDesigns" ("TenantId", "DefinitionId", "Id") ON DELETE RESTRICT NOT VALID;""");

            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" ADD CONSTRAINT "FK_FormDefinitionStates_FormRuleSets_TenantId_DefinitionId_Act~" FOREIGN KEY ("TenantId", "DefinitionId", "ActiveRuleSetId") REFERENCES tenant."FormRuleSets" ("TenantId", "DefinitionId", "Id") ON DELETE RESTRICT NOT VALID;""");

            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" ADD CONSTRAINT "FK_FormRecords_FormRecords_TenantId_CorrectionOfRecordId" FOREIGN KEY ("TenantId", "CorrectionOfRecordId") REFERENCES tenant."FormRecords" ("TenantId", "Id") ON DELETE RESTRICT NOT VALID;""");

            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" ADD CONSTRAINT "FK_FormRecords_FormRuleSets_TenantId_DefinitionId_RuleSetId" FOREIGN KEY ("TenantId", "DefinitionId", "RuleSetId") REFERENCES tenant."FormRuleSets" ("TenantId", "DefinitionId", "Id") ON DELETE RESTRICT NOT VALID;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""SELECT tenant.assert_form_workflow_can_roll_back();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.assert_form_workflow_can_roll_back();""");

            migrationBuilder.DropForeignKey(
                name: "FK_FormDefinitionStates_FormPdfDesigns_TenantId_DefinitionId_A~",
                schema: "tenant",
                table: "FormDefinitionStates");

            migrationBuilder.DropForeignKey(
                name: "FK_FormDefinitionStates_FormRuleSets_TenantId_DefinitionId_Act~",
                schema: "tenant",
                table: "FormDefinitionStates");

            migrationBuilder.DropForeignKey(
                name: "FK_FormRecords_FormRecords_TenantId_CorrectionOfRecordId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_FormRecords_FormRuleSets_TenantId_DefinitionId_RuleSetId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropTable(
                name: "FormActionRecipients",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormApprovalTasks",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormRecordDocuments",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormActionExecutions",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormPdfDesigns",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormRuleSets",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "CorrectedAtUtc",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "CorrectedByUserId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "CorrectionOfRecordId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "CorrectionReason",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "RuleSetId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "State",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "SupersededAtUtc",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "VoidReason",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "VoidedAtUtc",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "VoidedByUserId",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "ActivePdfDesignId",
                schema: "tenant",
                table: "FormDefinitionStates");

            migrationBuilder.DropColumn(
                name: "ActiveRuleSetId",
                schema: "tenant",
                table: "FormDefinitionStates");
        }
    }
}
