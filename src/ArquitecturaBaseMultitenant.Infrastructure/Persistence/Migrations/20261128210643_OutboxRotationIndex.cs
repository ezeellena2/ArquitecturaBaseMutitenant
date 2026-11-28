using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-113: la reserva lee la cola por turnos (prioridad, organización, espera) y para en la primera fila que puede salir.
    /// <list type="bullet">
    /// <item><c>IX_OutboxMessages_Rotation</c> reemplaza a <c>IX_OutboxMessages_Fairness</c>: las mismas columnas, sin lo que ya
    /// no sale (<c>NextAttemptAtUtc</c> nulo: agotó sus intentos o falló para siempre, y queda en la tabla con su motivo). Ese
    /// historial no se borra y queda dentro del rango de cada organización, así que cada turno lo recorría entero.</item>
    /// <item><c>IX_OutboxMessages_Due</c> sale: la reserva ya no lo usa, y solo cobraba en cada escritura de la tabla que más se
    /// escribe.</item>
    /// </list>
    /// La versión anterior no necesita ninguno de los dos que salen: su reserva ordena toda la cola lista, con ellos o sin ellos,
    /// y el índice nuevo le sirve igual. Todo va con <c>CONCURRENTLY</c>, que no frena las escrituras de las copias que siguen
    /// atendiendo y no corre dentro de una transacción (<c>suppressTransaction</c>), y por eso cada paso se puede repetir: un
    /// <c>CREATE INDEX CONCURRENTLY</c> que se corta deja un índice inválido con su nombre, que se suelta antes de volver a
    /// crearlo. EF no lo escribe así: el SQL va a mano, y el modelo ya tiene el índice nuevo.
    /// </summary>
    public partial class OutboxRotationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Rotation";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Rotation" ON platform."OutboxMessages" ("Priority", "TenantId", "NextAttemptAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed') AND "NextAttemptAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Fairness";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Due";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Due";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Due" ON platform."OutboxMessages" ("Priority", "NextAttemptAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Fairness";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Fairness" ON platform."OutboxMessages" ("Priority", "TenantId", "NextAttemptAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Rotation";""", suppressTransaction: true);
        }
    }
}
