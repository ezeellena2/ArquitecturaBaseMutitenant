using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los índices de la poda de sesiones por fecha de creación (KAN-710) y del rescate de acciones de formularios (KAN-702),
    /// solos y con CONCURRENTLY, cada creación precedida de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea
    /// repetible; el modelo ya los tiene.
    /// </summary>
    public partial class PeriodicJobsScanLessIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OpenIddictTokens_CreationDate";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OpenIddictTokens_CreationDate" ON platform."OpenIddictTokens" ("CreationDate");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OpenIddictAuthorizations_CreationDate";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OpenIddictAuthorizations_CreationDate" ON platform."OpenIddictAuthorizations" ("CreationDate");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionExecutions_StallPending";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionExecutions_StallPending" ON tenant."FormActionExecutions" ("TenantId", "CreatedAtUtc", "Id") WHERE "StallNoticedAtUtc" IS NULL AND "State" IN ('Failed', 'Uncertain');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_Unresolved";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionRecipients_Unresolved" ON tenant."FormActionRecipients" ("TenantId", "ExecutionId") WHERE "State" = 'Failed' OR ("State" = 'Unconfirmed' AND "FailureCode" IS DISTINCT FROM 'Reviewed');""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OpenIddictTokens_CreationDate";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OpenIddictAuthorizations_CreationDate";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionExecutions_StallPending";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_Unresolved";""", suppressTransaction: true);
        }
    }
}
