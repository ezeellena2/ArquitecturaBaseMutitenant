using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Lee la pertenencia a una organización en un ámbito independiente de la recepción del mensaje.</summary>
public interface IHelpdeskChatScope
{
    Task<Result<Guid>> ReadPeriodAsync(Guid tenantId,
        Func<ILinkedAccountScope, CancellationToken, Task<Result<Guid>>> read, CancellationToken ct);
}
