using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Primero acredita el costo y después lo aplica al presupuesto. Si se corta en el medio, la próxima pasada sigue desde ahí.</summary>
internal sealed class HelpdeskClassificationSettlementStep(IPlatformClassificationOfferService offers, IOpenRouterUsageService usage)
    : IHelpdeskClassificationSettlementStep
{
    public async Task<bool?> ExecuteAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        var credited = await offers.CreditAsync(target.OrganizationId, target.RequestId, ct);
        if (credited.IsFailure) return false;
        if (credited.Value is not { } attempt) return null;
        return (await usage.ReconcileAsync(attempt, ct)).IsSuccess;
    }
}
