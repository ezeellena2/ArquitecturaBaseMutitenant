using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppFormActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR 0060: excepción de preproducción. Reactivar una imagen anterior requiere resolver los vínculos nuevos.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<DateTime>(
                name: "LastInboundAtUtc",
                schema: "engagement",
                table: "WhatsAppConversationLinks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PendingCodeId",
                schema: "engagement",
                table: "WhatsAppConversationLinks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "State",
                schema: "engagement",
                table: "WhatsAppConversationLinks",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            // Solo se conserva la ventana si el número ya estaba verificado en la misma cuenta al entrar el mensaje.
            migrationBuilder.Sql("""DO $backfill$ DECLARE organization_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN""" +
                """ FOR organization_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' ORDER BY "Id" LOOP""" +
                """ PERFORM set_config('app.tenant_id', organization_id::text, true);""" +
                """ UPDATE engagement."WhatsAppConversationLinks" AS link SET "LastInboundAtUtc" = chat."LastInboundAtUtc" """ +
                """ FROM tenant."WhatsAppChats" AS chat JOIN identity."LoginMethods" AS method ON method."Type" = 'Phone' AND method."Value" = chat."WaId" """ +
                """ WHERE link."BusinessTenantId" = organization_id AND chat."TenantId" = organization_id AND chat."Id" = link."ChatId" """ +
                """ AND method."UserId" = link."AccountId" AND method."VerifiedAtUtc" <= chat."LastInboundAtUtc"; END LOOP;""" +
                """ PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END; $backfill$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La guarda es transaccional. La versión anterior mostraría como vinculada cualquier fila que quede.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE engagement."WhatsAppConversationLinks" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE engagement."WhatsAppConversationLinks" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $rollback$ BEGIN IF EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" WHERE "State" <> 0 OR "PendingCodeId" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppFormActions cannot be reverted with unlinked chats or pending verification'; END IF; END; $rollback$;""");
            migrationBuilder.Sql("""ALTER TABLE engagement."WhatsAppConversationLinks" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "LastInboundAtUtc",
                schema: "engagement",
                table: "WhatsAppConversationLinks");

            migrationBuilder.DropColumn(
                name: "PendingCodeId",
                schema: "engagement",
                table: "WhatsAppConversationLinks");

            migrationBuilder.DropColumn(
                name: "State",
                schema: "engagement",
                table: "WhatsAppConversationLinks");
        }
    }
}
