using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Cumple cada baja y cada retención a su hora (trabajo 2): el aviso queda guardado al pedir la baja y al retener cada copia, y nadie
/// recorre las cuentas por reloj.
/// </summary>
public interface IAccountDeletionTriggerService : IQueuedMessageConsumer<ProcessAccountDeletion>
{
    /// <summary>
    /// Vuelve a dejar el aviso de cada baja pedida y de cada copia retenida, también de las que vencen más adelante: las que anotó la versión
    /// anterior, que no dejaba aviso, y las que se perdieron con la cola.
    /// </summary>
    Task<Result> RequestPendingAsync(CancellationToken cancellationToken);
}
