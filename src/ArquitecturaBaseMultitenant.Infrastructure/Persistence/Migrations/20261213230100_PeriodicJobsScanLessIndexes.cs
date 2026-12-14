using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los índices de la poda de sesiones por fecha de creación (KAN-710), del rescate de acciones de formularios (KAN-702)
    /// y de los archivos liberados sin los que el rescate abandonó (KAN-707),
    /// solos y con CONCURRENTLY, cada creación precedida de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea
    /// repetible; el modelo ya los tiene. Los de archivos liberados van con otro nombre y el viejo sale acá mismo, después del
    /// <c>CREATE</c>: todavía no hay producción, así que ninguna versión que conviva lo lee.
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
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_StoredFiles_ReleasedRetryable";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_StoredFiles_ReleasedRetryable" ON tenant."StoredFiles" ("TenantId", "ReleasedAtUtc", "Id") WHERE "ReleasedAtUtc" IS NOT NULL AND "CleanupAttempts" < 10;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_StoredFiles_TenantId_ReleasedAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformStoredFiles_ReleasedRetryable";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_PlatformStoredFiles_ReleasedRetryable" ON platform."PlatformStoredFiles" ("ReleasedAtUtc", "Id") WHERE "ReleasedAtUtc" IS NOT NULL AND "CleanupAttempts" < 10;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformStoredFiles_ReleasedAtUtc_Id";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_StoredFiles_TenantId_ReleasedAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_StoredFiles_TenantId_ReleasedAtUtc_Id" ON tenant."StoredFiles" ("TenantId", "ReleasedAtUtc", "Id") WHERE "ReleasedAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_StoredFiles_ReleasedRetryable";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformStoredFiles_ReleasedAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_PlatformStoredFiles_ReleasedAtUtc_Id" ON platform."PlatformStoredFiles" ("ReleasedAtUtc", "Id") WHERE "ReleasedAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformStoredFiles_ReleasedRetryable";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OpenIddictTokens_CreationDate";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OpenIddictAuthorizations_CreationDate";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionExecutions_StallPending";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_Unresolved";""", suppressTransaction: true);
        }
    }
}
