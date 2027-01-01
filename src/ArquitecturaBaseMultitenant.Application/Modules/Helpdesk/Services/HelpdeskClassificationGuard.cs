using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Comprueba el pedido del turno en su organización antes de ofrecer opciones o entregar una respuesta.</summary>
internal sealed class HelpdeskClassificationGuard(HelpdeskSyncGuard scope, IHelpdeskInboxRepository requests,
    IHelpdeskClassificationCatalog catalog) : IHelpdeskClassificationSource
{
    public async Task<HelpdeskClassificationAccess?> ReadAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        if (!target.IsValid || scope.TenantId != target.OrganizationId || !await scope.IsEnabledAsync(ct)) return null;
        var request = await requests.ReadRequestAsync(target.RequestId, ct);
        if (request is not { DeliveryState: HelpdeskDeliveryState.Uncertain, JiraId: null }
            || request.TenantId != target.OrganizationId || request.Id != target.RequestId
            || request.Status == HelpdeskRequestStatus.Deleted) return null;

        HelpdeskClassificationOptions? options;
        try
        {
            options = await catalog.FindAsync(target, request.Revision, request.Type, ct);
        }
        catch (Exception ex) when (DatabaseFailure.IsTransient(ex) || ex is TimeoutException or HttpRequestException)
        {
            options = null;
        }
        ct.ThrowIfCancellationRequested();
        if (scope.TenantId != target.OrganizationId || !await scope.IsEnabledAsync(ct)
            || (await requests.ReadRequestAsync(target.RequestId, ct))?.Revision != request.Revision) return null;

        return options is null ? new(target, Guid.Empty, true, false, [], [])
            : new(target, options.AuthorizationId, true, true, options.Priorities, options.Components);
    }
}
