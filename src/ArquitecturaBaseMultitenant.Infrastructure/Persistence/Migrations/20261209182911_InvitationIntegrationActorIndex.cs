using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InvitationIntegrationActorIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_IntegrationIssuer";""",
                suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_IntegrationIssuer" ON tenant."Invitations" ("TenantId", "InviterIntegrationCredentialId") WHERE "InviterIntegrationCredentialId" IS NOT NULL;""",
                suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE tenant."Invitations" VALIDATE CONSTRAINT "FK_Invitations_IntegrationCredential";""",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El índice cae al quitar su columna en InvitationIntegrationActor.Down, después de su guarda de datos.
        }
    }
}
