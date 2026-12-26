using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Cumple cada baja y cada retención a su hora (trabajo 2): el aviso queda guardado al pedir la baja y al retener cada copia, y nadie
/// recorre las cuentas por reloj.
/// </summary>
public interface IAccountDeletionTriggerService : IQueuedMessageConsumer<ProcessAccountDeletion>
{
    /// <summary>
    /// Vuelve a dejar el aviso de una página de bajas pedidas o de copias retenidas, también de las que vencen más adelante: las que anotó la
    /// versión anterior, que no dejaba aviso, y las que se perdieron con la cola. Devuelve desde dónde sigue la próxima, o null si no queda.
    /// </summary>
    Task<Result<RetentionCursor?>> RequestPendingAsync(AccountDeletionStage stage, RetentionCursor? after, CancellationToken cancellationToken);
}
