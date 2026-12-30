using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SealAssistantProposal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<string>(
                name: "SealedJson",
                schema: "tenant",
                table: "AssistantProposals",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El dueño de la migración no tiene organización. Bajo el mismo bloqueo y transacción,
            // debe encontrar los sellos de cualquier organización antes de permitir quitar la columna.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."AssistantProposals" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantProposals" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantProposals" WHERE "SealedJson" IS NOT NULL) THEN RAISE EXCEPTION 'A sealed assistant proposal cannot be represented by the previous schema.'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantProposals" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "SealedJson",
                schema: "tenant",
                table: "AssistantProposals");
        }
    }
}
