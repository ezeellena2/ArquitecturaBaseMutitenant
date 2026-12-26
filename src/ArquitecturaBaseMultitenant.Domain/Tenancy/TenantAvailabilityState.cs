namespace ArquitecturaBaseMultitenant.Domain.Tenancy;

/// <summary>
/// Si se puede trabajar ahora con los datos de una organización (ADR 0081). Es aparte de <see cref="TenantStatus"/>: una
/// organización en mantenimiento sigue activa, y nadie la suspendió ni la cerró.
/// </summary>
public enum TenantAvailabilityState
{
    Available,

    /// <summary>Se están moviendo sus datos: el acceso de empresa queda en pausa, también para leer.</summary>
    Maintenance,

    /// <summary>La base donde están sus datos no responde.</summary>
    DataUnavailable,
}
