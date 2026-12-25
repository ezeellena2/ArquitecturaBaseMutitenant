using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lista sólo metadatos vencidos pendientes, sin abrir alcances ni leer copias personales.</summary>
public interface IConsumerDataRetentionReader
{
    /// <summary>Hasta cien por llamada, por vencimiento e Id, después de <paramref name="after"/>.</summary>
    Task<IReadOnlyList<ConsumerDataRetentionRow>> ListExpiredAsync(DateTime nowUtc, RetentionCursor? after, int maximumCount,
        CancellationToken cancellationToken);
}
