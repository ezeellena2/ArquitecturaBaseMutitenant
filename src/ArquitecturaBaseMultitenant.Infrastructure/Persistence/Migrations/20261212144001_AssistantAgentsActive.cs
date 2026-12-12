using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class AssistantAgentsActive : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR 0060, E24: ambos campos se agregan antes de que cambie la ruta de configuración.
        // La clave canónica previa se completa con IdentifierNormalizer en la primera escritura bajo lock.
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.AddColumn<bool>(name: "IsActive", schema: "tenant", table: "AssistantAgents", type: "boolean",
            nullable: false, defaultValue: true);
        migrationBuilder.AddColumn<string>(name: "NormalizedName", schema: "tenant", table: "AssistantAgents",
            type: "character varying(120)", maxLength: 120, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""LOCK TABLE tenant."AssistantAgents" IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."AssistantAgents" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantAgents" WHERE NOT "IsPrimary" OR NOT "IsActive") THEN RAISE EXCEPTION 'AssistantAgentsActive cannot be reverted while extra or inactive assistants exist'; END IF; END $$;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."AssistantAgents" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.DropColumn(name: "IsActive", schema: "tenant", table: "AssistantAgents");
        migrationBuilder.DropColumn(name: "NormalizedName", schema: "tenant", table: "AssistantAgents");
    }
}
