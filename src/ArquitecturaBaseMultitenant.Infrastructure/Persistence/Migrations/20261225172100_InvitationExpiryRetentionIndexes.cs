using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los índices de los vencimientos sin registrar y de las vencidas para purgar, solos y con CONCURRENTLY, cada creación precedida
    /// de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea repetible; el modelo ya los tiene. El primero reemplaza con
    /// otro nombre al que también guardaba las revocadas a tiempo, que no se registran nunca. El viejo sale acá mismo, después del
    /// <c>CREATE</c>: el nuevo cumple la misma condición que piden las consultas de las dos versiones.
    /// </summary>
    public partial class InvitationExpiryRetentionIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_ExpiryToRecord";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_ExpiryToRecord" ON tenant."Invitations" ("ExpiresAtUtc", "TenantId", "Id") WHERE "ExpiryRecordedAtUtc" IS NULL AND ("Status" = 'Pending' OR ("Status" = 'Revoked' AND "RevokedAtUtc" >= "ExpiresAtUtc"));""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_ExpiredToPurge";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_ExpiredToPurge" ON tenant."Invitations" ("TenantId", "ExpiresAtUtc", "Id") WHERE "Status" = 'Pending' AND "ExpiryRecordedAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_UnrecordedExpiry";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_UnrecordedExpiry";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_UnrecordedExpiry" ON tenant."Invitations" ("ExpiresAtUtc", "TenantId", "Id") WHERE "ExpiryRecordedAtUtc" IS NULL AND "Status" IN ('Pending', 'Revoked');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_ExpiredToPurge";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_ExpiryToRecord";""", suppressTransaction: true);
        }
    }
}
