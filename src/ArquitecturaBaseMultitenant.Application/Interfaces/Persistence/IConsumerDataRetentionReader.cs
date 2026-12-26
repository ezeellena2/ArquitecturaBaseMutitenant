using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lista sólo metadatos vencidos pendientes, sin abrir alcances ni leer copias personales.</summary>
public interface IConsumerDataRetentionReader
{
    /// <summary>
    /// Las de ese espacio personal que tocan ahora, hasta cien por llamada, por vencimiento e Id, después de <paramref name="after"/>. La que
    /// falló espera su próximo intento.
    /// </summary>
    Task<IReadOnlyList<ConsumerDataRetentionRow>> ListExpiredAsync(Guid consumerTenantId, DateTime nowUtc, RetentionCursor? after, int maximumCount,
        CancellationToken cancellationToken);

    /// <summary>Una página de las copias sin reemplazar, venzan cuando venzan, por vencimiento e Id, después de <paramref name="after"/>.</summary>
    Task<IReadOnlyList<PendingConsumerRetentionRow>> ListPendingAsync(RetentionCursor? after, int limit, CancellationToken cancellationToken);
}
