using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// Consume las señales del retiro de Flows (<see cref="CheckWhatsAppFlowDeprecation"/>, KAN-440 y trabajo 13) en el alcance de su
/// organización, o en el de Plataforma si no traen ninguna.
/// </summary>
public interface IWhatsAppFlowDeprecationTriggerService : IQueuedMessageConsumer<CheckWhatsAppFlowDeprecation>
{
    /// <summary>
    /// Al arrancar una copia, le deja una señal a cada organización con algo abierto, y agenda otra vuelta para cuando ya no quede ninguna
    /// copia de la versión anterior.
    /// </summary>
    Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken);
}
