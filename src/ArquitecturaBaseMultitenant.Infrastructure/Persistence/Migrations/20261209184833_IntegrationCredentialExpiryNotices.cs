using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationCredentialExpiryNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Los índices excluyen las bajas. Se crean antes de la columna y fuera de la transacción.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_IntegrationCredentialSecrets_ExpiryDiscovery";""",
                suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_IntegrationCredentialSecrets_ExpiryDiscovery" ON identity."IntegrationCredentialSecrets" ("ExpiresAtUtc", "TenantId") WHERE "RevokedAtUtc" IS NULL;""",
                suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_IntegrationCredentialSecrets_ExpiryWindow";""",
                suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_IntegrationCredentialSecrets_ExpiryWindow" ON identity."IntegrationCredentialSecrets" ("TenantId", "ExpiresAtUtc", "CredentialId") WHERE "RevokedAtUtc" IS NULL;""",
                suppressTransaction: true);

            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiryNoticeForUtc",
                schema: "identity",
                table: "IntegrationCredentialSecrets",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_IntegrationCredentialSecrets_ExpiryDiscovery";""",
                suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_IntegrationCredentialSecrets_ExpiryWindow";""",
                suppressTransaction: true);

            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.DropColumn(
                name: "ExpiryNoticeForUtc",
                schema: "identity",
                table: "IntegrationCredentialSecrets");
        }
    }
}
