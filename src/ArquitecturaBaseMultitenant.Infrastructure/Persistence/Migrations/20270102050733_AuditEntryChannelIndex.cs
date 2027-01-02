using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditEntryChannelIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La auditoría es de las tablas que más crecen: el índice del filtro por canal se arma sin frenar lo que se guarda.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AuditEntries_Channel";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AuditEntries_Channel" ON tenant."AuditEntries" ("TenantId", "Channel", "OccurredAtUtc", "Id") WHERE "Channel" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AuditEntries_Channel";""", suppressTransaction: true);
        }
    }
}
