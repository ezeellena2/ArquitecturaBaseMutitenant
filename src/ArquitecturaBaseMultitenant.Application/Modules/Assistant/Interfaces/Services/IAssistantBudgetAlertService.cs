using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantBudgetAlertService : IQueuedMessageConsumer<RecheckAssistantBudgetAlerts>
{
    /// <summary>Al arrancar una copia, vuelve a mirar los avisos que quedaron pendientes sin una señal que los despierte.</summary>
    Task<Result> RequestRecoveryAsync(CancellationToken ct);
}
