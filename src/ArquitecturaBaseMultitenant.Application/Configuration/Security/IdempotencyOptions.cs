using System.ComponentModel.DataAnnotations;

namespace ArquitecturaBaseMultitenant.Application.Configuration.Security;

/// <summary>
/// Cuánto vale una clave idempotente (E9), en Idempotency: 24 horas, como siempre.
/// </summary>
public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    [Range(1, 168)]
    public int ValidityHours { get; init; } = 24;

    /// <summary>Ventana de retención técnica de vínculos <c>DurableReference</c> del núcleo (ADR 0077 §3, KAN-457).</summary>
    [Range(1, 365)]
    public int DurableRetentionDays { get; init; } = 30;

    /// <summary>
    /// Una reserva <c>DurableReference</c> en curso, sin respuesta y sin vínculo, más vieja que esto, quedó de una copia que
    /// murió antes del commit: el reintento la retoma en vez de esperar a que venza. Tiene que superar lo que tarda el pedido
    /// más largo (la subida, su cola y la transacción).
    /// </summary>
    [Range(5, 1440)]
    public int StaleReservationMinutes { get; init; } = 15;
}
