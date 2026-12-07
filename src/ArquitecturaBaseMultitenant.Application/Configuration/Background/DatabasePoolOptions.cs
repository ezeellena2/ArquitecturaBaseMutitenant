using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Presupuesto de conexiones PostgreSQL por copia de la Api (ADR 0076 §6): 5 para la app, 3 para Wolverine,
/// 2 para Hangfire y 1 para la salud (11 en total por copia).
/// </summary>
public sealed class DatabasePoolOptions
{
    public const string SectionName = "Database:Pools";

    [Range(1, 50)]
    public int App { get; init; } = 5;

    [Range(1, 20)]
    public int Messaging { get; init; } = 3;

    [Range(1, 20)]
    public int Jobs { get; init; } = 2;

    [Range(1, 5)]
    public int Health { get; init; } = 1;
}
