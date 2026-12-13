namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Un ítem pendiente que el turno de una organización reclamó en la tabla del módulo (ADR 0080 §2): su id y cuántas veces
/// falló antes.
/// </summary>
public sealed record OrganizationTurnItem(Guid Id, int Attempts)
{
    /// <summary>
    /// Qué versión del ítem se reclamó, cuando la fila puede cambiar de contenido mientras se procesa (la ráfaga de un chat
    /// que recibe otro mensaje): el reintento y el abandono se anotan solo si la fila sigue en esa versión.
    /// </summary>
    public Guid? Version { get; init; }

    /// <summary>El instante que acompaña a <see cref="Version"/> (el vencimiento de la ráfaga reclamada).</summary>
    public DateTime? VersionAtUtc { get; init; }
}

/// <summary>Qué pasó con un ítem del tramo: terminó (en cualquier estado final) o hay que reintentarlo más tarde.</summary>
public enum OrganizationTurnItemOutcome
{
    Done,
    RetryLater,
}
