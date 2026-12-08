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
}
