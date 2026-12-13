using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class WhatsAppAuthoring : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<Guid>(name: "ProposalId", schema: "tenant", table: "WhatsAppAssistantActions", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "Proposal", schema: "tenant", table: "WhatsAppAssistantActions", type: "bytea", nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.DropColumn(name: "Proposal", schema: "tenant", table: "WhatsAppAssistantActions");
        migrationBuilder.DropColumn(name: "ProposalId", schema: "tenant", table: "WhatsAppAssistantActions");
    }
}
