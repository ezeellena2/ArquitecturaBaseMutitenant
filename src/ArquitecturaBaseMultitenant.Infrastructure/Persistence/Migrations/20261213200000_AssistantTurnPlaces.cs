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
    /// corte es repetible; el modelo ya los tiene. Las columnas cambian con las dos tablas bloqueadas juntas antes del primer DDL, en
    /// el orden en que las toma la reserva de un turno (la fila del turno y después los topes): la migración no queda con una
    /// tabla ya cambiada esperando la otra.
    /// </summary>
    public partial class AssistantTurnPlaces : Migration
    {
        // Volver atrás perdería una consulta que espera su lugar (la versión anterior no la ve ni la despierta) o un tope que
        // Plataforma cambió: se niega si hay alguno, con las tablas bloqueadas y antes de tocar sus columnas. Los dos índices
        // ya se borraron antes, fuera de la transacción (lo suprimido va primero y un DO suprimido no es repetible): si se niega,
        // la migración queda aplicada sin ellos, que solo aceleran las consultas abiertas.
        private const string DownGuard = """DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."AssistantTurnWorks" WHERE "QueuedAtUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."AssistantPlatformSettings" WHERE "MaxConcurrentTurnsPerOrganization" <> 10 OR "MaxConcurrentPlatformKeyTurns" <> 50) THEN RAISE EXCEPTION 'AssistantTurnPlaces cannot be downgraded with a turn waiting for its place or a changed limit'; END IF; END $$;""";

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
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantTurnWorks", platform."AssistantPlatformSettings" IN ACCESS EXCLUSIVE MODE;""");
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
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantTurnWorks", platform."AssistantPlatformSettings" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql(DownGuard);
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
