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
}
