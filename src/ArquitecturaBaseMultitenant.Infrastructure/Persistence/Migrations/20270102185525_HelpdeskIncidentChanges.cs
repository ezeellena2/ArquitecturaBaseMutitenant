using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskIncidentChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Prefijo repetible fuera de la transacción. El índice no usa la columna nueva.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_HelpdeskIncidents_Pending";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_HelpdeskIncidents_Pending" ON platform."HelpdeskIncidents" ("OrganizationId", "Id") WHERE "UnverifiedSinceUtc" IS NOT NULL OR "PendingMessageId" IS NOT NULL OR "JiraId" IS NULL;""", suppressTransaction: true);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "JiraUpdatedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_HelpdeskIncidents_Pending";""", suppressTransaction: true);

            // La fecha no se pierde: la búsqueda diaria de Jira la vuelve a informar.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.DropColumn(
                name: "JiraUpdatedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents");
        }
    }
}
