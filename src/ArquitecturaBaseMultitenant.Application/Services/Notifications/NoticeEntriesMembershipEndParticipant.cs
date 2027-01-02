using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Al salir o dar de baja la cuenta retira solo los avisos del período que terminó, incluidos los guardados.</summary>
internal sealed class NoticeEntriesMembershipEndParticipant(INoticeEntryCleanupRepository cleanup, ITenantContext tenant)
    : IMembershipEndParticipant
{
    public Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ct.ThrowIfCancellationRequested();
        if (tenant.RequiredTenantId != context.TenantId || context.TenantId == Guid.Empty)
            throw Invariant.Broken("Notice cleanup needs the departing member's organization scope.");
        // Una invitación que nunca se aceptó no tiene historial. No buscar el período actual de la cuenta.
        if (context.PeriodId is not { } periodId) return Task.CompletedTask;
        if (periodId == Guid.Empty || context.MemberId == Guid.Empty)
            throw Invariant.Broken("Notice cleanup requires a valid membership and period.");
        return cleanup.DeletePeriodAsync(context.MemberId, periodId, ct);
    }
}
