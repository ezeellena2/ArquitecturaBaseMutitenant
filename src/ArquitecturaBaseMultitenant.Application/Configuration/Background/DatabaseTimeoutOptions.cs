using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Tiempo máximo de cada sentencia PostgreSQL dentro de un pedido HTTP (KAN-725): una consulta que se escapa (sin índice o
/// con un filtro raro) se corta en el servidor en lugar de ocupar una conexión del pool hasta los 30 s de Npgsql. Los
/// trabajos de fondo no lo llevan; quien necesita otro tope dentro de un pedido lo fija con <c>SET LOCAL statement_timeout</c>
/// en su transacción, como el alcance de solo lectura de los reportes.
/// </summary>
public sealed class DatabaseTimeoutOptions
{
    public const string SectionName = "Database:Timeouts";

    [Range(1, 60)]
    public int RequestStatementSeconds { get; init; } = 5;
}
