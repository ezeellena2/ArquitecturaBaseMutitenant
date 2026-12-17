using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Presupuesto de conexiones PostgreSQL por copia de la Api (ADR 0076 §6): 10 para la app, 4 para las lecturas en scope
/// propio de la caché compartida (separadas del pool de transacciones para no trabarse con <c>UnitOfWork</c>), 2 para
/// Hangfire y 1 para la salud. El publicador y el receptor de RabbitMQ usan sus propias conexiones.
/// </summary>
public sealed class DatabasePoolOptions
{
    public const string SectionName = "Database:Pools";

    [Range(1, 200)]
    public int App { get; init; } = 10;

    [Range(1, 20)]
    public int Cache { get; init; } = 4;

    [Range(1, 20)]
    public int Jobs { get; init; } = 2;

    [Range(1, 5)]
    public int Health { get; init; } = 1;
}
