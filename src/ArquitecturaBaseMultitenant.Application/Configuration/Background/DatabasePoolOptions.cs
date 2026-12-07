using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Background;

/// <summary>
/// Presupuesto de conexiones PostgreSQL por copia de la Api (ADR 0076 §6): 100 para la app (el tope de Npgsql de antes),
/// 3 para Wolverine, 2 para Hangfire y 1 para la salud. La app no baja de ahí hasta que la E10 B7 fije el número con la nube:
/// un pedido que, dentro de su transacción, carga la caché en un scope propio toma una segunda conexión, y con un pool
/// chico unos pocos pedidos así se traban entre ellos hasta el plazo de Npgsql (<c>WhatsAppWebhookConcurrencyTests</c>).
/// </summary>
public sealed class DatabasePoolOptions
{
    public const string SectionName = "Database:Pools";

    [Range(1, 200)]
    public int App { get; init; } = 100;

    [Range(1, 20)]
    public int Messaging { get; init; } = 3;

    [Range(1, 20)]
    public int Jobs { get; init; } = 2;

    [Range(1, 5)]
    public int Health { get; init; } = 1;
}
