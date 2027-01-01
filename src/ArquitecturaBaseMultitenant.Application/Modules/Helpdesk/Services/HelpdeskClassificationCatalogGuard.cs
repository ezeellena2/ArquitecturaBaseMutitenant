using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo ofrece la selección de esa revisión si sigue vinculada a la misma autorización de Plataforma.</summary>
internal sealed class HelpdeskClassificationCatalogGuard(IPlatformClassificationReader platform,
    IHelpdeskClassificationOptionsReader selections, HelpdeskClassificationOfferReader? preparation = null) : IHelpdeskClassificationCatalog
{
    public async Task<HelpdeskClassificationOptions?> FindAsync(HelpdeskTicketTarget target, int revision,
        HelpdeskRequestType type, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!target.IsValid || revision < 1 || !Enum.IsDefined(type)) return null;
        if (preparation is not null && !await preparation.PrepareAsync(target, revision, type, ct)) return null;
        var binding = (await platform.FindAsync(target.OrganizationId, target.RequestId, ct))?.Binding;
        if (binding?.Request.Classification is not { } grant
            || grant.OrganizationId != target.OrganizationId || grant.RequestId != target.RequestId
            || binding.Actor is not { Access: Access.Platform, OrganizationId: null, PeriodId: null }
            || binding.Actor.UserId == Guid.Empty || binding.ConnectionVersion == 0 || binding.LimitsVersion == 0
            || !OpenRouterUsagePolicy.ValidClassification(binding.Request, binding.Account, binding.ConnectionId)) return null;

        var row = await selections.ReadAsync(target, grant.AuthorizationId, ct);
        if (row is null || row.Target != target || row.Revision != revision || row.Type != type
            || row.Options.AuthorizationId != grant.AuthorizationId) return null;

        // La lectura de opciones puede haber esperado mientras se renovaba la conexión o se retiraba el permiso.
        var current = await platform.FindAsync(target.OrganizationId, target.RequestId, ct);
        ct.ThrowIfCancellationRequested();
        return current?.Binding == binding ? row.Options : null;
    }
}
