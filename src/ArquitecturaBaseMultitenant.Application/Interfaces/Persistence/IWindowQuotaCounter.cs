using ArquitecturaBaseMultitenant.Application.Models.Quotas;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Contador durable de una organización. Usa la UoW activa del dueño de la operación.</summary>
public interface IWindowQuotaCounter
{
    /// <summary>Suma la misma cantidad a todos los cubos si tienen lugar. El dueño sella las claves y la cantidad que admitió.</summary>
    Task<WindowQuotaTally> TryReserveAsync(IReadOnlyList<WindowQuotaBucket> buckets, int amount, CancellationToken ct);

    /// <summary>
    /// Devuelve el cupo de una operación que no llegó a intentar el efecto. El dueño toma su lock y transiciona a liberada
    /// una sola vez en esta misma UoW, usando las claves y cantidad selladas.
    /// </summary>
    Task ReleaseAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, CancellationToken ct);
}
