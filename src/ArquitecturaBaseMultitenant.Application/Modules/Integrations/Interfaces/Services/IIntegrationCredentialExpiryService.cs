using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

/// <summary>
/// Avisa en vivo, una sola vez por vencimiento, que una credencial entró en su última semana. La campana lo calcula al leer: el aviso solo
/// la refresca a quien la tiene abierta.
/// </summary>
public interface IIntegrationCredentialExpiryService : IQueuedMessageConsumer<CheckIntegrationCredentialExpiries>
{
    /// <summary>
    /// Vuelve a dejar, en la organización del alcance, el aviso de cada credencial vigente sin avisar: las que creó la versión anterior, que no
    /// lo dejaba, y los que se perdieron con la cola.
    /// </summary>
    Task<Result> RequestPendingAsync(CancellationToken cancellationToken);
}
