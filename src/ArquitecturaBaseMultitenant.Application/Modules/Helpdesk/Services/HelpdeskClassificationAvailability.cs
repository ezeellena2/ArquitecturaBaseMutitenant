using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo anuncia disponibilidad previa. No consulta al proveedor ni expone la tarifa, el saldo o el resultado.</summary>
internal sealed class HelpdeskClassificationAvailability(HelpdeskClassificationTermsResolver terms)
{
    internal async Task<bool> AvailableAsync(HelpdeskSettingsResponse? limits, CancellationToken ct)
    {
        try
        {
            return await terms.ResolveAsync(limits?.Version, ct) is not null;
        }
        catch (Exception ex) when (DatabaseFailure.IsTransient(ex) || ex is TimeoutException or ConcurrencyConflictException)
        {
            return false;
        }
    }
}
