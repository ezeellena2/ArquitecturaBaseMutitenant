using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class WhatsAppAuthoringLatestIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppAssistantActions_LatestProposal";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_WhatsAppAssistantActions_LatestProposal" ON tenant."WhatsAppAssistantActions" ("TenantId", "ChatId", "DecidedAtUtc", "Id") WHERE "ProposalId" IS NOT NULL;""", suppressTransaction: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppAssistantActions_LatestProposal";""", suppressTransaction: true);
    }
}
