using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class AssistantHomeAuthoringEngine : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

        migrationBuilder.AddColumn<string>(
            name: "AuthoringHandoffKind",
            schema: "platform",
            table: "AssistantTurnWorks",
            type: "character varying(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "AuthoringHandoffProposalId",
            schema: "platform",
            table: "AssistantTurnWorks",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "AuthoringAfterSequence",
            schema: "platform",
            table: "AssistantFinancialOperations",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "AuthoringPrice",
            schema: "platform",
            table: "AssistantFinancialOperations",
            type: "jsonb",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE platform."AssistantTurnWorks", platform."AssistantFinancialOperations" IN ACCESS EXCLUSIVE MODE;""");
        // Interrumpe el rollback si una política ocultara filas, sin cambiar la configuración RLS de ninguna tabla.
        migrationBuilder.Sql("SET LOCAL row_security = off;");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."AssistantTurnWorks" WHERE ("ChannelId" IS NULL AND "EngineVersion" = 5) OR "AuthoringHandoffKind" IS NOT NULL OR "AuthoringHandoffProposalId" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."AssistantFinancialOperations" WHERE "AuthoringAfterSequence" IS NOT NULL OR "AuthoringPrice" IS NOT NULL) THEN RAISE EXCEPTION 'An assistant home authoring handoff cannot be represented by the previous schema.'; END IF; END $$;""");
        migrationBuilder.DropColumn(name: "AuthoringPrice", schema: "platform", table: "AssistantFinancialOperations");
        migrationBuilder.DropColumn(name: "AuthoringAfterSequence", schema: "platform", table: "AssistantFinancialOperations");
        migrationBuilder.DropColumn(name: "AuthoringHandoffProposalId", schema: "platform", table: "AssistantTurnWorks");
        migrationBuilder.DropColumn(name: "AuthoringHandoffKind", schema: "platform", table: "AssistantTurnWorks");
    }
}
