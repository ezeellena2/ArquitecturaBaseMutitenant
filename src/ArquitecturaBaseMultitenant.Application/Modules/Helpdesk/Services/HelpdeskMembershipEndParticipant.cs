using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Al terminar el período sale de «Míos». El pedido conserva el autor de ese período hasta la baja de la cuenta.</summary>
internal sealed class HelpdeskMembershipEndParticipant(IHelpdeskAccountDeletionCleanupRepository cleanup, ITenantContext tenant)
    : IMembershipEndParticipant
{
    public Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (tenant.RequiredTenantId != context.TenantId)
            throw Invariant.Broken("Support membership cleanup requires the departing member's organization scope.");
        return context.UserId is { } userId && context.PeriodId is { } periodId
            ? cleanup.RemoveParticipationAsync(userId, periodId, ct) : Task.CompletedTask;
    }
}
