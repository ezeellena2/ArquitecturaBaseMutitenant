using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>El permiso no se hereda al volver a la organización. Las invitaciones sin período no concedieron acceso.</summary>
internal sealed class WhatsAppMembershipEndParticipant(ITenantContext tenant, IWhatsAppAssistantAccessRepository repository)
    : IMembershipEndParticipant
{
    public Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.TenantId != tenant.RequiredTenantId)
            throw Invariant.Broken("The departing member and the consent must belong to the same organization.");
        if (context is not { UserId: { } user, PeriodId: { } period }) return Task.CompletedTask;
        return repository.RevokeAsync(user, period, ct);
    }
}
