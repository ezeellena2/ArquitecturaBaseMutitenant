using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El pedido, la reserva del turno y su señal se confirman en el mismo guardado.</summary>
internal sealed class HelpdeskTurnWriter(ITenantContext tenant, IOrganizationTurnQueue turns) : IHelpdeskTurnWriter
{
    public Task SendAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return turns.TrySendAsync(id => new SyncHelpdeskRequests(tenantId, id), TimeSpan.Zero, ct);
    }
}
