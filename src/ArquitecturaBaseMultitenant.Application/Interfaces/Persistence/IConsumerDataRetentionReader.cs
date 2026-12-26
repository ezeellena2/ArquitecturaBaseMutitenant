using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lista sólo metadatos vencidos pendientes, sin abrir alcances ni leer copias personales.</summary>
public interface IConsumerDataRetentionReader
{
    /// <summary>Las de ese espacio personal, hasta cien por llamada, por vencimiento e Id, después de <paramref name="after"/>.</summary>
    Task<IReadOnlyList<ConsumerDataRetentionRow>> ListExpiredAsync(Guid consumerTenantId, DateTime nowUtc, RetentionCursor? after, int maximumCount,
        CancellationToken cancellationToken);

    /// <summary>Los espacios personales con copias sin reemplazar y hasta cuándo se retienen, venzan cuando venzan, sin repetir.</summary>
    Task<IReadOnlyList<PendingConsumerRetentionRow>> ListPendingAsync(CancellationToken cancellationToken);
}
