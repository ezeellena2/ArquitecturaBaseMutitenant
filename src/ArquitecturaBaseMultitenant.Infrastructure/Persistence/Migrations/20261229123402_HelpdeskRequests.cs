using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "HelpdeskRequests",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuthorPeriodId = table.Column<Guid>(type: "uuid", nullable: true),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: true),
                    Origin = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Visibility = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Screen = table.Column<string>(type: "text", nullable: true),
                    ScreenPath = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    LastTraceId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ApiVersion = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StatusChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeliveryState = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    JiraId = table.Column<string>(type: "text", nullable: true),
                    JiraKey = table.Column<string>(type: "text", nullable: true),
                    JiraUpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RefreshPendingSinceUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FirstMissingAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskRequests", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HelpdeskRequests_Author", "(\"AuthorId\" IS NULL) = (\"AuthorPeriodId\" IS NULL) AND (\"CredentialId\" IS NULL OR \"AuthorId\" IS NULL)");
                    table.CheckConstraint("CK_HelpdeskRequests_Private", "\"Visibility\" <> 'Private' OR \"Origin\" = 'Web'");
                    table.ForeignKey(
                        name: "FK_HelpdeskRequests_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskSettings",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestsPerHour = table.Column<int>(type: "integer", nullable: false),
                    MaxCaptures = table.Column<int>(type: "integer", nullable: false),
                    MaxCaptureMegabytes = table.Column<int>(type: "integer", nullable: false),
                    ClosedRetentionDays = table.Column<int>(type: "integer", nullable: false),
                    InactiveRetentionDays = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskSettings", x => x.Id);
                    table.CheckConstraint("CK_HelpdeskSettings_ClosedRetentionDays", "\"ClosedRetentionDays\" BETWEEN 30 AND 365");
                    table.CheckConstraint("CK_HelpdeskSettings_InactiveRetentionDays", "\"InactiveRetentionDays\" BETWEEN 180 AND 730");
                    table.CheckConstraint("CK_HelpdeskSettings_MaxCaptureMegabytes", "\"MaxCaptureMegabytes\" BETWEEN 1 AND 10");
                    table.CheckConstraint("CK_HelpdeskSettings_MaxCaptures", "\"MaxCaptures\" BETWEEN 0 AND 10");
                    table.CheckConstraint("CK_HelpdeskSettings_RequestsPerHour", "\"RequestsPerHour\" BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_HelpdeskSettings_RetentionOrder", "\"InactiveRetentionDays\" >= \"ClosedRetentionDays\"");
                    table.CheckConstraint("CK_HelpdeskSettings_Singleton", "\"Id\" = '00000000-0000-0000-0000-000000000020'");
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskTickets",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Origin = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    IsPrivate = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StatusChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeliveryState = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    JiraId = table.Column<string>(type: "text", nullable: true),
                    JiraKey = table.Column<string>(type: "text", nullable: true),
                    JiraUpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskTickets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskParticipants",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskParticipants", x => new { x.TenantId, x.RequestId, x.UserId, x.PeriodId });
                    table.ForeignKey(
                        name: "FK_HelpdeskParticipants_HelpdeskRequests_TenantId_RequestId",
                        columns: x => new { x.TenantId, x.RequestId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskRequests",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskRequestFiles",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskRequestFiles", x => new { x.TenantId, x.RequestId, x.Position });
                    table.CheckConstraint("CK_HelpdeskRequestFiles_Position", "\"Position\" >= 0");
                    table.ForeignKey(
                        name: "FK_HelpdeskRequestFiles_HelpdeskRequests_TenantId_RequestId",
                        columns: x => new { x.TenantId, x.RequestId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskRequests",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HelpdeskRequestFiles_StoredFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskParticipants_TenantId_UserId_PeriodId_RequestId",
                schema: "tenant",
                table: "HelpdeskParticipants",
                columns: new[] { "TenantId", "UserId", "PeriodId", "RequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequestFiles_TenantId_FileId_RequestId",
                schema: "tenant",
                table: "HelpdeskRequestFiles",
                columns: new[] { "TenantId", "FileId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_ClosedAtUtc_TenantId_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "ClosedAtUtc", "TenantId", "Id" },
                filter: "\"ClosedAtUtc\" IS NOT NULL AND \"RefreshPendingSinceUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_LastChangedAtUtc_TenantId_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "LastChangedAtUtc", "TenantId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_AuthorId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "AuthorId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_CredentialId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "CredentialId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_JiraId",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "JiraId" },
                unique: true,
                filter: "\"JiraId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_JiraKey_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "JiraKey", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_NextAttemptAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "NextAttemptAtUtc", "Id" },
                filter: "\"NextAttemptAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_Status_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_Title_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "Title", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskRequests_TenantId_Type_Id",
                schema: "tenant",
                table: "HelpdeskRequests",
                columns: new[] { "TenantId", "Type", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_CreatedAtUtc_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_DeliveryState_CreatedAtUtc_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "DeliveryState", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_JiraId",
                schema: "platform",
                table: "HelpdeskTickets",
                column: "JiraId",
                unique: true,
                filter: "\"JiraId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_JiraKey_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "JiraKey", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_OrganizationId_CreatedAtUtc_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "OrganizationId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_Status_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_Title_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "Title", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskTickets_Type_Id",
                schema: "platform",
                table: "HelpdeskTickets",
                columns: new[] { "Type", "Id" });
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskRequests");
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskParticipants");
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskRequestFiles");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."HelpdeskRequests", tenant."HelpdeskParticipants", tenant."HelpdeskRequestFiles", platform."HelpdeskTickets", platform."HelpdeskSettings" TO mt_app;""");
            migrationBuilder.Sql("""CREATE INDEX "IX_HelpdeskRequests_Title_search" ON tenant."HelpdeskRequests" USING gin (public.f_unaccent(lower("Title")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_HelpdeskRequests_JiraKey_search" ON tenant."HelpdeskRequests" USING gin (public.f_unaccent(lower("JiraKey")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_HelpdeskTickets_Title_search" ON platform."HelpdeskTickets" USING gin (public.f_unaccent(lower("Title")) public.gin_trgm_ops);""");
            migrationBuilder.Sql("""CREATE INDEX "IX_HelpdeskTickets_JiraKey_search" ON platform."HelpdeskTickets" USING gin (public.f_unaccent(lower("JiraKey")) public.gin_trgm_ops);""");
            AddHelpdeskRoutes(migrationBuilder);
            migrationBuilder.Sql("""CREATE POLICY helpdesk_retention_discovery ON tenant."HelpdeskRequests" FOR SELECT TO mt_owner USING ("ClosedAtUtc" IS NOT NULL OR "LastChangedAtUtc" <= CURRENT_TIMESTAMP); CREATE FUNCTION tenant.list_organizations_with_expired_helpdesk_requests( inactive_before_utc timestamptz, closed_before_utc timestamptz, reconciled boolean, after_tenant uuid, max_tenants integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $function$ SELECT r."TenantId" FROM tenant."HelpdeskRequests" AS r WHERE r."TenantId" > after_tenant AND (r."LastChangedAtUtc" <= inactive_before_utc OR (r."ClosedAtUtc" <= closed_before_utc AND r."RefreshPendingSinceUtc" IS NULL AND (reconciled OR r."JiraId" IS NULL))) GROUP BY r."TenantId" ORDER BY r."TenantId" LIMIT greatest(0, least(max_tenants, 100)) $function$; REVOKE ALL ON FUNCTION tenant.list_organizations_with_expired_helpdesk_requests(timestamptz,timestamptz,boolean,uuid,integer) FROM PUBLIC; GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_expired_helpdesk_requests(timestamptz,timestamptz,boolean,uuid,integer) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            GuardHelpdeskRoutes(migrationBuilder);
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskParticipants" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequestFiles" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."HelpdeskRequests") OR EXISTS (SELECT FROM tenant."HelpdeskParticipants") OR EXISTS (SELECT FROM tenant."HelpdeskRequestFiles") OR EXISTS (SELECT FROM platform."HelpdeskTickets") OR EXISTS (SELECT FROM platform."HelpdeskSettings") THEN RAISE EXCEPTION 'Support cannot be removed with data'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskParticipants" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequestFiles" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_expired_helpdesk_requests(timestamptz,timestamptz,boolean,uuid,integer);");
            RemoveHelpdeskRoutes(migrationBuilder);
            migrationBuilder.DropTable(
                name: "HelpdeskParticipants",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "HelpdeskRequestFiles",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "HelpdeskSettings",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "HelpdeskTickets",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "HelpdeskRequests",
                schema: "tenant");
        }

        private const string SupportBranch =
            "    WHEN 'helpdesk' THEN identity_name='helpdesk.sync-requests' AND scope_id IS NOT NULL ";

        private static void AddHelpdeskRoutes(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("INSERT INTO dispatch.routes(family,generation,rabbit) VALUES ('helpdesk',1,false);");
            migrationBuilder.Sql(HelpdeskMessageRoute(SupportBranch));
            migrationBuilder.Sql(HelpdeskTurnRoute(SupportBranch));
            migrationBuilder.Sql("""CREATE POLICY helpdesk_wakeup_discovery ON tenant."HelpdeskRequests" FOR SELECT TO mt_owner USING ("NextAttemptAtUtc" IS NOT NULL);""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_helpdesk_requests(cutoff_utc timestamptz, now_utc timestamptz, after_tenant uuid, max_tenants integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog AS $function$ SELECT r."TenantId" FROM tenant."HelpdeskRequests" r JOIN platform."Tenants" t ON t."Id"=r."TenantId" WHERE r."TenantId">after_tenant AND r."NextAttemptAtUtc" IS NOT NULL AND r."CreatedAtUtc"<=cutoff_utc AND t."Kind"='Business' AND t."Status"='Active' AND EXISTS (SELECT FROM platform."TenantFeatures" f WHERE f."TenantId"=r."TenantId" AND f."FeatureKey"='helpdesk' AND f."Enabled" AND (f."ExpiresAtUtc" IS NULL OR f."ExpiresAtUtc">now_utc)) GROUP BY r."TenantId" ORDER BY r."TenantId" LIMIT greatest(0,least(max_tenants,100)) $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_helpdesk_requests(timestamptz,timestamptz,uuid,integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_helpdesk_requests(timestamptz,timestamptz,uuid,integer) TO mt_app;");
        }

        // Después de SET LOCAL lock_timeout y antes de retirar la primera pieza. La ruta comparte su bloqueo con el productor.
        private static void GuardHelpdeskRoutes(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("LOCK TABLE dispatch.routes, dispatch.turn_reservations, dispatch.dispatch_events IN ACCESS EXCLUSIVE MODE;");
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT FROM dispatch.routes WHERE family='helpdesk' AND rabbit) OR EXISTS (SELECT FROM dispatch.turn_reservations WHERE contract='helpdesk.sync-requests') OR EXISTS (SELECT FROM dispatch.dispatch_events WHERE queue='helpdesk') THEN RAISE EXCEPTION 'Cannot remove an active support route or lose its work'; END IF; END $$;");
        }

        // Después de la guarda de datos y antes de soltar las tablas.
        private static void RemoveHelpdeskRoutes(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_helpdesk_requests(timestamptz,timestamptz,uuid,integer);");
            migrationBuilder.Sql("""DROP POLICY helpdesk_wakeup_discovery ON tenant."HelpdeskRequests";""");
            migrationBuilder.Sql(HelpdeskMessageRoute(string.Empty));
            migrationBuilder.Sql(HelpdeskTurnRoute(string.Empty));
            migrationBuilder.Sql("DELETE FROM dispatch.routes WHERE family='helpdesk';");
        }

        private static string HelpdeskMessageRoute(string support) =>
            "CREATE OR REPLACE FUNCTION messaging.route_message(family_name text, identity_name text, scope_id uuid, body bytea, delay interval) " +
            "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
            "DECLARE route dispatch.routes%ROWTYPE; event_key uuid; caller_id uuid; doc jsonb; " +
            "BEGIN " +
            // Una sola ruta por la clave primaria family de dispatch.routes.
            "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
            "  IF NOT route.rabbit THEN RETURN false; END IF; " +
            "  IF identity_name IS NULL OR NOT (CASE family_name " + support +
            "    WHEN 'forms' THEN identity_name IN ('forms.execute-action','forms.reconcile-action','forms.notify-stalled-action','forms.read-document','forms.extract-document','forms.auto-load-document','forms.prepare-published-document-rereads','forms.resume-activation') " +
            "    WHEN 'formpublications' THEN identity_name IN ('forms.execute-publication') " +
            "    WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.sync-templates','whatsapp.check-flow-deprecation','whatsapp.copy-form-action-notices','whatsapp.copy-form-action-notice','whatsapp.trigger-broadcast','whatsapp.check-broadcasts','whatsapp.recheck-broadcasts') " +
            "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document') " +
            "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
            "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','identity.expire-data-export','invitations.check-expiries','integrations.check-credential-expiries') " +
            "    WHEN 'files' THEN identity_name IN ('assistant.delete-released-files','identity.prepare-data-export') " +
            "    WHEN 'assistant' THEN identity_name IN ('assistant.execute-turn','assistant.transcribe-audio') " +
            "    WHEN 'outbox' THEN identity_name IN ('messaging.drain-outbox') " +
            "    WHEN 'whatsappinbound' THEN identity_name IN ('whatsapp.drain-inbound') " +
            "    ELSE false END) THEN RAISE EXCEPTION 'Invalid queue contract'; END IF; " +
            "  caller_id := nullif(current_setting('app.tenant_id',true),'')::uuid; " +
            "  doc := convert_from(body,'UTF8')::jsonb; " +
            "  IF delay IS NULL OR delay<interval '0' OR body IS NULL OR jsonb_typeof(doc)<>'object' " +
            "     OR NOT (doc ? 'TenantId') OR (doc->>'TenantId')::uuid IS DISTINCT FROM scope_id " +
            "     OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
            "     OR (identity_name='whatsapp.trigger-broadcast' AND (scope_id IS NULL OR coalesce((doc->>'BroadcastId')::uuid,'00000000-0000-0000-0000-000000000000'::uuid)='00000000-0000-0000-0000-000000000000'::uuid)) " +
            "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','identity.prepare-data-export','identity.expire-data-export','whatsapp.recheck-broadcasts') " +
            "             THEN scope_id IS NOT NULL " +
            "             WHEN identity_name='whatsapp.resend-lost-flow-reply' AND caller_id IS NULL THEN scope_id IS NULL " +
            "             ELSE scope_id IS DISTINCT FROM caller_id END) " +
            "  THEN RAISE EXCEPTION 'Invalid dispatch scope or schedule'; END IF; " +
            "  event_key := gen_random_uuid(); " +
            "  INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,delivery_at,route_generation) " +
            "    VALUES(event_key,route.origin,event_key,1,identity_name,1,family_name,body,scope_id, " +
            "      CASE WHEN delay>interval '0' THEN clock_timestamp()+delay END,route.generation); " +
            "  RETURN true; END $$;";

        private static string HelpdeskTurnRoute(string support) =>
            "CREATE OR REPLACE FUNCTION messaging.hold_turn(family_name text, identity_name text, scope_id uuid, lane_id integer, token uuid, operation text, delay interval, ttl interval) " +
            "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
            "DECLARE key_id uuid := coalesce(scope_id,'00000000-0000-0000-0000-000000000000'::uuid); active boolean; instant timestamptz; " +
            "BEGIN " +
            "  SELECT origin IS NOT NULL INTO STRICT active FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
            "  IF NOT active THEN RETURN NULL; END IF; " +
            "  IF identity_name IS NULL OR NOT (CASE family_name " + support +
            "      WHEN 'forms' THEN identity_name='forms.execute-action' " +
            "      WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.copy-form-action-notices','whatsapp.check-broadcasts') " +
            "      WHEN 'whatsappassistant' THEN identity_name='whatsapp.run-assistant-turns' " +
            "      WHEN 'whatsapptranscription' THEN identity_name='whatsapp.transcribe-chat-audios' " +
            "      ELSE false END) " +
            "    OR scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
            "    OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
            "    OR token IS NULL OR lane_id IS NULL OR lane_id<0 OR lane_id>(CASE WHEN identity_name='whatsapp.run-assistant-turns' THEN 3 ELSE 0 END) " +
            "  THEN RAISE EXCEPTION 'Invalid turn scope'; END IF; " +
            "  IF operation='release' THEN " +
            "    DELETE FROM dispatch.turn_reservations WHERE contract=identity_name AND tenant_key=key_id AND lane=lane_id AND turn_id=token; " +
            "    RETURN FOUND; " +
            "  END IF; " +
            "  IF operation IS NULL OR operation NOT IN ('enqueue','consume','replace') OR delay IS NULL OR delay<interval '0' OR ttl IS NULL OR ttl<=delay " +
            "  THEN RAISE EXCEPTION 'Invalid turn duration'; END IF; " +
            "  instant := clock_timestamp(); " +
            "  INSERT INTO dispatch.turn_reservations AS m(contract,tenant_key,lane,turn_id,due_at,expires_at) " +
            "    VALUES(identity_name,key_id,lane_id,token,instant+delay,instant+ttl) " +
            "    ON CONFLICT(contract,tenant_key,lane) DO UPDATE SET turn_id=excluded.turn_id,due_at=excluded.due_at,expires_at=excluded.expires_at " +
            "    WHERE m.turn_id=token OR m.expires_at<=clock_timestamp() OR (operation='enqueue' AND m.due_at>excluded.due_at) OR operation='replace'; " +
            "  RETURN FOUND; " +
            "END $$;";
    }
}
