using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Presupuesto de conexiones PostgreSQL por copia de la Api (ADR 0076 §6): 10 para la app, 4 para las lecturas en scope
/// propio de la caché compartida (separadas del pool de transacciones para no trabarse con <c>UnitOfWork</c>), 4 para
/// Wolverine (<c>LISTEN</c>, lock de liderazgo y colas), 2 para Hangfire y 1 para la salud (21 con pool por copia, más hasta una sin pool por worker de Hangfire).
/// </summary>
public sealed class DatabasePoolOptions
{
    public const string SectionName = "Database:Pools";

    [Range(1, 200)]
    public int App { get; init; } = 10;

    [Range(1, 20)]
    public int Cache { get; init; } = 4;

    [Range(1, 20)]
    public int Messaging { get; init; } = 4;

    [Range(1, 20)]
    public int Jobs { get; init; } = 2;

    [Range(1, 5)]
    public int Health { get; init; } = 1;
}
