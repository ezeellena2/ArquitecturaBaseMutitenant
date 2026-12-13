using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-708: los lugares de las consultas del Inicio. Los dos topes van a la configuración de Plataforma, con su valor de
    /// defecto en la base, y cada turno anota desde cuándo espera su lugar (<c>QueuedAtUtc</c>, nula: la versión anterior no la
    /// escribe ni la lee, ADR 0060). Los índices parciales de las consultas abiertas, por organización y por clave, van primero,
    /// fuera de la transacción y con CONCURRENTLY, cada creación precedida de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c>, así un
    /// corte es repetible; el modelo ya los tiene.
    /// </summary>
    public partial class AssistantTurnPlaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantTurnWorks_OpenByFunding";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantTurnWorks_OpenByFunding" ON platform."AssistantTurnWorks" ("Funding", "CreatedAtUtc", "Id") WHERE "ChannelId" IS NULL AND ("Status" = 'Pending' OR "Status" = 'Running');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantTurnWorks_OpenByScope";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantTurnWorks_OpenByScope" ON platform."AssistantTurnWorks" ("ScopeTenantId", "CreatedAtUtc", "Id") WHERE "ChannelId" IS NULL AND ("Status" = 'Pending' OR "Status" = 'Running');""", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "QueuedAtUtc",
                schema: "platform",
                table: "AssistantTurnWorks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxConcurrentPlatformKeyTurns",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 50);

            migrationBuilder.AddColumn<int>(
                name: "MaxConcurrentTurnsPerOrganization",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 10);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantTurnWorks_OpenByFunding";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantTurnWorks_OpenByScope";""", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.DropColumn(
                name: "QueuedAtUtc",
                schema: "platform",
                table: "AssistantTurnWorks");

            migrationBuilder.DropColumn(
                name: "MaxConcurrentPlatformKeyTurns",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "MaxConcurrentTurnsPerOrganization",
                schema: "platform",
                table: "AssistantPlatformSettings");
        }
    }
}
