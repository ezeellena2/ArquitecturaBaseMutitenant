using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Al reactivar, siempre deja señal. El consumidor revisa después del commit si quedó algo para pasar.</summary>
internal sealed class HelpdeskActivationObserver(ITenantContext tenant, IHelpdeskTurnWriter turns) : IModuleActivationObserver
{
    public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken)
    {
        if (featureKey != HelpdeskFeature.Key) return Task.CompletedTask;
        if (tenantId != tenant.RequiredTenantId) throw Invariant.Broken("Support activation requires its organization scope.");
        return turns.SendAsync(cancellationToken);
    }
}
