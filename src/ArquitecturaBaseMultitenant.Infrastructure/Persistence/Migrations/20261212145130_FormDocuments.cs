using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "FormDocuments",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceMessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Inbox = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SenderUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    SenderContactId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceRow = table.Column<int>(type: "integer", nullable: true),
                    ReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UnreadReason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    DiscardReason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeleteAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CandidateDefinitionIds = table.Column<Guid[]>(type: "uuid[]", nullable: true),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    Read = table.Column<byte[]>(type: "bytea", nullable: true),
                    Proposed = table.Column<byte[]>(type: "bytea", nullable: true),
                    SearchText = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormDocuments", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FormDocuments_FormVersion", "(\"DefinitionId\" IS NULL) = (\"VersionId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FormDocuments_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "tenant",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormDocuments_FormVersions_TenantId_DefinitionId_VersionId",
                        columns: x => new { x.TenantId, x.DefinitionId, x.VersionId },
                        principalSchema: "tenant",
                        principalTable: "FormVersions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormDocuments_StoredFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormDocuments_TenantId_CompanyId",
                schema: "tenant",
                table: "FormDocuments",
                columns: new[] { "TenantId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormDocuments_TenantId_DefinitionId_VersionId",
                schema: "tenant",
                table: "FormDocuments",
                columns: new[] { "TenantId", "DefinitionId", "VersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormDocuments_TenantId_FileId",
                schema: "tenant",
                table: "FormDocuments",
                columns: new[] { "TenantId", "FileId" });

            migrationBuilder.CreateIndex(
                name: "IX_FormDocuments_TenantId_SenderUserId_Id",
                schema: "tenant",
                table: "FormDocuments",
                columns: new[] { "TenantId", "SenderUserId", "Id" },
                filter: "\"SenderUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FormDocuments_TenantId_SourceMessageId_SourceRow",
                schema: "tenant",
                table: "FormDocuments",
                columns: new[] { "TenantId", "SourceMessageId", "SourceRow" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
            migrationBuilder.EnableTenantRls("tenant", "FormDocuments");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormDocuments" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDocuments" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDocuments" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDocuments") THEN RAISE EXCEPTION 'The received documents have data.'; END IF; END $$;""");

            migrationBuilder.DropTable(
                name: "FormDocuments",
                schema: "tenant");
        }
    }
}
