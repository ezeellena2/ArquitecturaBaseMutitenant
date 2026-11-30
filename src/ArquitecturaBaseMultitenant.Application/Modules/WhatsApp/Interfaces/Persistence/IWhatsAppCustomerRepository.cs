using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Contactos de la organización del claim. Exige la transacción del caso de uso.</summary>
public interface IWhatsAppCustomerRepository
{
    /// <summary>Serializa el alta de contactos de la organización: la entrada y la importación no crean el mismo número dos veces.</summary>
    Task LockAsync(CancellationToken ct);
    /// <summary>
    /// El contacto con ese número, con su fila bloqueada (<c>FOR UPDATE</c>) hasta el commit: la entrada y la importación lo
    /// actualizan, y la que llega segunda espera a la otra en vez de chocar por versión. Uno agregado en esta misma transacción
    /// vuelve sin bloquear, porque todavía no tiene fila.
    /// </summary>
    Task<WhatsAppCustomer?> GetByWaIdForUpdateAsync(string waId, CancellationToken ct);
    /// <summary>Los contactos con esos números, con sus filas bloqueadas en orden de <c>Id</c> hasta el commit.</summary>
    Task<IReadOnlyList<WhatsAppCustomer>> ListByWaIdsForUpdateAsync(IReadOnlyCollection<string> waIds, CancellationToken ct);
    Task<WhatsAppCustomer?> GetAsync(Guid id, uint? expectedVersion, CancellationToken ct);
    void Add(WhatsAppCustomer customer);
}
