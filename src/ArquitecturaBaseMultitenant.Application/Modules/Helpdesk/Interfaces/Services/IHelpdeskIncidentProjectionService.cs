using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Publica o retira primero en la organización y confirma después el mismo corte en la central.</summary>
internal interface IHelpdeskIncidentProjectionService
{
    Task<Result<HelpdeskIncidentWorkRow?>> ProjectAsync(HelpdeskFailureKey key, bool cleanup, bool reconciled, CancellationToken ct);
    Task<Result> ConfirmAsync(HelpdeskIncidentWorkRow expected, CancellationToken ct);
}
