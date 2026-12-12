using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class WhatsAppTeamAssistants : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR 0060, E24: las versiones anteriores ignoran estos ids opcionales y las filas anteriores quedan nulas.
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.AddColumn<Guid>(name: "AssistantId", schema: "tenant", table: "WhatsAppTeams", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "AgentId", schema: "tenant", table: "WhatsAppAssistantActions", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "SentByAgentId", schema: "tenant", table: "WhatsAppFlowSessions", type: "uuid", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppTeams", tenant."WhatsAppAssistantActions", tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppTeams" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppAssistantActions" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppTeams" WHERE "AssistantId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppAssistantActions" WHERE "AgentId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "SentByAgentId" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppTeamAssistants cannot be reverted while assignments or assistant attribution exist'; END IF; END $$;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppAssistantActions" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppTeams" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.DropColumn(name: "SentByAgentId", schema: "tenant", table: "WhatsAppFlowSessions");
        migrationBuilder.DropColumn(name: "AgentId", schema: "tenant", table: "WhatsAppAssistantActions");
        migrationBuilder.DropColumn(name: "AssistantId", schema: "tenant", table: "WhatsAppTeams");
    }
}
