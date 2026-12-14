using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Tiempo máximo de cada sentencia PostgreSQL dentro de un pedido HTTP (KAN-725): una consulta que se escapa (sin índice o
/// con un filtro raro) se corta en el servidor en lugar de ocupar una conexión del pool hasta los 30 s de Npgsql. Los
/// trabajos de fondo no lo llevan. Una ruta que lee o escribe una planilla entera lo amplía a
/// <see cref="LongRequestStatementSeconds"/> declarando <c>[LongRunningStatements]</c>; el alcance de solo lectura de los reportes
/// fija el suyo con <c>SET LOCAL statement_timeout</c> en su transacción.
/// </summary>
public sealed class DatabaseTimeoutOptions
{
    public const string SectionName = "Database:Timeouts";

    [Range(1, 60)]
    public int RequestStatementSeconds { get; init; } = 5;

    /// <summary>
    /// El tope de las rutas que leen o escriben una planilla entera (exportaciones e importaciones), que declaran
    /// <c>[LongRunningStatements]</c>: 30 s, el mismo que tenían antes por defecto de Npgsql.
    /// </summary>
    [Range(1, 300)]
    public int LongRequestStatementSeconds { get; init; } = 30;
}
