using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// E14 (B8, §3 y decisión 270): sesiones durables de formularios enviados por WhatsApp (<c>tenant."WhatsAppFlowSessions"</c>),
    /// referencia desde <c>tenant."WhatsAppChatMessages"</c> y tiempo para contestar en <c>tenant."WhatsAppOrganizationSettings"</c>
    /// (<c>FlowSessionHours</c>, 24 por defecto) y <c>platform."WhatsAppPlatformSettings"</c> (<c>MaxFlowSessionHours</c>, 168 por defecto).
    /// Excepción T27 de ADR 0060: <c>WhatsAppChatMessageKind.Form</c>, la variante Flow del outbox y el <c>nfm_reply</c> se escriben en el
    /// mismo despliegue que los lee, porque no hay un valor neutro y todavía no hay despliegue a producción (la E10 va después del bloque).
    /// </summary>
    public partial class WhatsAppFlowSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "MaxFlowSessionHours",
                schema: "platform",
                table: "WhatsAppPlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 168);

            migrationBuilder.AddColumn<int>(
                name: "FlowSessionHours",
                schema: "tenant",
                table: "WhatsAppOrganizationSettings",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<Guid>(
                name: "FlowSessionId",
                schema: "tenant",
                table: "WhatsAppChatMessages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WhatsAppFlowSessions",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Inbox = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RecipientUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecipientContactId = table.Column<Guid>(type: "uuid", nullable: true),
                    SentByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    BindingId = table.Column<Guid>(type: "uuid", nullable: false),
                    FormName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Culture = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ErrorCode = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ErrorFieldLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ResponseMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProtectedOffer = table.Column<string>(type: "text", nullable: true),
                    OfferHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppFlowSessions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WhatsAppFlowSessions_Recipient", "(\"Inbox\" = 'Internal' AND \"RecipientContactId\" IS NULL) OR (\"Inbox\" = 'Customers' AND \"RecipientUserId\" IS NULL AND \"RecipientContactId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WhatsAppFlowSessions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WhatsAppFlowSessions_WhatsAppChats_TenantId_ConversationId",
                        columns: x => new { x.TenantId, x.ConversationId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppChats",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WhatsAppFlowSessions_WhatsAppCustomers_TenantId_RecipientCo~",
                        columns: x => new { x.TenantId, x.RecipientContactId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppCustomers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WhatsAppFlowSessions_WhatsAppFlowBindings_TenantId_BindingId",
                        columns: x => new { x.TenantId, x.BindingId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppFlowBindings",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowSessions_TenantId_BindingId",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                columns: new[] { "TenantId", "BindingId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowSessions_TenantId_ConversationId",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                columns: new[] { "TenantId", "ConversationId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowSessions_TenantId_RecipientContactId",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                columns: new[] { "TenantId", "RecipientContactId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowSessions_TenantId_ResponseMessageId",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                columns: new[] { "TenantId", "ResponseMessageId" },
                unique: true,
                filter: "\"ResponseMessageId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppFlowSessions_TokenHash",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "WhatsAppFlowSessions");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"WhatsAppFlowSessions\" TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."WhatsAppPlatformSettings" IN ACCESS EXCLUSIVE MODE; LOCK TABLE tenant."WhatsAppOrganizationSettings" IN ACCESS EXCLUSIVE MODE; LOCK TABLE tenant."WhatsAppChatMessages" IN ACCESS EXCLUSIVE MODE; LOCK TABLE tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."WhatsAppOrganizationSettings" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions") OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" WHERE "Kind" = 'Form' OR "FlowSessionId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppOrganizationSettings" WHERE "FlowSessionHours" <> 24) OR EXISTS (SELECT 1 FROM platform."WhatsAppPlatformSettings" WHERE "MaxFlowSessionHours" <> 168) THEN RAISE EXCEPTION 'WhatsApp Flow session data or custom session hours cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppOrganizationSettings" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "WhatsAppFlowSessions",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "MaxFlowSessionHours",
                schema: "platform",
                table: "WhatsAppPlatformSettings");

            migrationBuilder.DropColumn(
                name: "FlowSessionHours",
                schema: "tenant",
                table: "WhatsAppOrganizationSettings");

            migrationBuilder.DropColumn(
                name: "FlowSessionId",
                schema: "tenant",
                table: "WhatsAppChatMessages");
        }
    }
}
