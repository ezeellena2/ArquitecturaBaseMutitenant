using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantTurnDiscoveryService
{
    Task<Result<IReadOnlyList<AssistantTurnDiscovery>>> ReserveReadyAsync(CancellationToken ct);

    Task<Result<AssistantTurnDiscovery?>> ReserveAsync(Guid turnId, CancellationToken ct);
}
