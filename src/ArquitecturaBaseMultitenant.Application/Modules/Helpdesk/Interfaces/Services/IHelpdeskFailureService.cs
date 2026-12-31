using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Recibe una captura de B20 en el ámbito ya establecido, sin elegir otra organización ni hacer envíos.</summary>
internal interface IHelpdeskFailureService
{
    Task<Result<HelpdeskFailureAction>> ConsumeAsync(HelpdeskFailure failure, CancellationToken ct);
}
