using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Trabajo de una organización. La activación y la recuperación usan el mismo turno que el alta.</summary>
public interface IHelpdeskSyncService : IOrganizationTurnWork<SyncHelpdeskRequests>
{
    Task<Result> ResumeAsync(CancellationToken ct);
}
