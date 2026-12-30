using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Tras renovar la generación, verifica el período del lector incluso cuando tiene lectura total.</summary>
internal sealed class HelpdeskVideoDeliveryGuard(HelpdeskAccessGuard access, IHelpdeskRequestReader requests)
{
    internal async Task<bool> CanDeliverAsync(HelpdeskPlaybackGrant grant, CancellationToken ct)
    {
        // Plataforma ya hizo la comprobación final dentro de su ámbito auditado, antes de restaurarlo.
        if (grant.Target.ParentId.HasValue) return true;
        var member = await access.CheckMemberAsync(ct);
        if (member.IsFailure || member.Value.PeriodId != grant.Viewer.PeriodId
            || member.Value.UserId != grant.Viewer.UserId || member.Value.TenantId != grant.Viewer.TenantId) return false;
        var row = await requests.FindCaptureScopeAsync(grant.Target.ResourceId, grant.Target.FileId, ct, member.Value);
        return row is not null && member.Value.Policy.CanRead(row.Scope, row.Participates);
    }
}
