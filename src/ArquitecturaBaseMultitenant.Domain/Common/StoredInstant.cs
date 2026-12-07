namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>
/// Un instante con la precisión que guarda <c>timestamptz</c>, en microsegundos: lo que responde quien lo escribe es lo mismo que
/// después se lee de la base, y un replay devuelve exactamente los mismos instantes.
/// </summary>
public static class StoredInstant
{
    /// <summary>Corta <paramref name="value"/> a microsegundos, hacia atrás, sin cambiar su <see cref="DateTime.Kind"/>.</summary>
    public static DateTime Truncate(DateTime value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));
}
