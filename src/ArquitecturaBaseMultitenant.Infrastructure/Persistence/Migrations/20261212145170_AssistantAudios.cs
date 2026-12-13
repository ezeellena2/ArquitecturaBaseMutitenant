using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public sealed partial class AssistantAudios : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR 0060: columnas aditivas. El único registro del archivo sigue en StoredFiles.
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<Guid>(name: "AudioRequestId", schema: "tenant", table: "AssistantMessages", type: "uuid", nullable: true);
        migrationBuilder.CreateTable(
            name: "AssistantAudios",
            schema: "tenant",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                FileId = table.Column<Guid>(type: "uuid", nullable: false),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: true),
                State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                Transcript = table.Column<byte[]>(type: "bytea", nullable: true),
                ProviderModelId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                DeadlineAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CallStartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AssistantAudios", row => new { row.TenantId, row.Id });
                table.ForeignKey("FK_AssistantAudios_Tenants_TenantId", row => row.TenantId,
                    principalSchema: "platform", principalTable: "Tenants", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_AssistantAudios_StoredFiles_TenantId_FileId", row => new { row.TenantId, row.FileId },
                    principalSchema: "tenant", principalTable: "StoredFiles", principalColumns: ["TenantId", "Id"], onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_AssistantAudios_Conversation", row => new { row.TenantId, row.ConversationId },
                    principalSchema: "tenant", principalTable: "AssistantConversations", principalColumns: ["TenantId", "Id"], onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_AssistantAudios_TenantId_RequestId", schema: "tenant", table: "AssistantAudios",
            columns: ["TenantId", "RequestId"], unique: true);
        migrationBuilder.CreateIndex("IX_AssistantAudios_TenantId_OwnerUserId_Id", schema: "tenant", table: "AssistantAudios",
            columns: ["TenantId", "OwnerUserId", "Id"]);
        migrationBuilder.CreateIndex("IX_AssistantAudios_TenantId_ConversationId_Id", schema: "tenant", table: "AssistantAudios",
            columns: ["TenantId", "ConversationId", "Id"]);
        migrationBuilder.CreateIndex("IX_AssistantAudios_TenantId_FileId", schema: "tenant", table: "AssistantAudios",
            columns: ["TenantId", "FileId"]);
        migrationBuilder.CreateIndex("IX_AssistantAudios_TenantId_CreatedAtUtc_Id", schema: "tenant", table: "AssistantAudios",
            columns: ["TenantId", "CreatedAtUtc", "Id"], filter: "\"ConversationId\" IS NULL");
        migrationBuilder.CreateIndex("IX_AssistantAudios_CreatedAtUtc_TenantId", schema: "tenant", table: "AssistantAudios",
            columns: ["CreatedAtUtc", "TenantId"], filter: "\"ConversationId\" IS NULL");
        migrationBuilder.EnableTenantRls("tenant", "AssistantAudios");
        migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."AssistantAudios" TO mt_app;""");
        migrationBuilder.Sql("""CREATE POLICY assistant_retention_discovery ON tenant."AssistantAudios" FOR SELECT TO mt_owner USING (true);""");
        migrationBuilder.Sql(CurrentDiscovery);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."AssistantAudios", tenant."AssistantMessages" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."AssistantAudios" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."AssistantMessages" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT FROM tenant."AssistantAudios") OR EXISTS (SELECT FROM tenant."AssistantMessages" WHERE "AudioRequestId" IS NOT NULL) THEN RAISE EXCEPTION 'Assistant audio exists and cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."AssistantAudios" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."AssistantMessages" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql(PreviousDiscovery);
        migrationBuilder.DropTable("AssistantAudios", schema: "tenant");
        migrationBuilder.DropColumn("AudioRequestId", schema: "tenant", table: "AssistantMessages");
    }

    private const string PreviousDiscovery = """CREATE OR REPLACE FUNCTION tenant.list_assistant_tenants_with_due_retention(cutoff_utc timestamp with time zone, unbound_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT due.id FROM (SELECT c."TenantId" AS id FROM tenant."AssistantConversationActivities" a JOIN tenant."AssistantConversations" c ON c."TenantId" = a."TenantId" AND c."Id" = a."Id" WHERE NOT c."IsSaved" AND a."LastActivityAtUtc" <= cutoff_utc UNION SELECT att."TenantId" AS id FROM tenant."AssistantAttachments" att WHERE att."MessageId" IS NULL AND att."CreatedAtUtc" < unbound_before_utc UNION SELECT cl."TenantId" AS id FROM tenant."AssistantFileCleanups" cl) AS due ORDER BY due.id $function$;""";
    private const string CurrentDiscovery = """CREATE OR REPLACE FUNCTION tenant.list_assistant_tenants_with_due_retention(cutoff_utc timestamp with time zone, unbound_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT due.id FROM (SELECT c."TenantId" AS id FROM tenant."AssistantConversationActivities" a JOIN tenant."AssistantConversations" c ON c."TenantId" = a."TenantId" AND c."Id" = a."Id" WHERE NOT c."IsSaved" AND a."LastActivityAtUtc" <= cutoff_utc UNION SELECT att."TenantId" AS id FROM tenant."AssistantAttachments" att WHERE att."MessageId" IS NULL AND att."CreatedAtUtc" < unbound_before_utc UNION SELECT cl."TenantId" AS id FROM tenant."AssistantFileCleanups" cl UNION SELECT audio."TenantId" AS id FROM tenant."AssistantAudios" audio WHERE audio."ConversationId" IS NULL AND audio."CreatedAtUtc" <= unbound_before_utc) AS due ORDER BY due.id $function$;""";
}
