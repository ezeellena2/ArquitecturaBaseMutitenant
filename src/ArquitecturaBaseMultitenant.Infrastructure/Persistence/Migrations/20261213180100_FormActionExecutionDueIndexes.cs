using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0080 (KAN-700): el índice parcial de las acciones de Formularios que esperan su turno, por organización y próxima
    /// vez, para el reclamo del turno y el descubrimiento del rescate. Va solo y con CONCURRENTLY, precedido de su
    /// <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea repetible (como <c>WhatsAppChatFileDueIndexes</c>); el
    /// modelo ya lo tiene.
    /// </summary>
    public partial class FormActionExecutionDueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionExecutions_DueWork";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionExecutions_DueWork" ON tenant."FormActionExecutions" ("TenantId", "NextAttemptAtUtc") WHERE "NextAttemptAtUtc" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionExecutions_DueWork";""", suppressTransaction: true);
        }
    }
}
