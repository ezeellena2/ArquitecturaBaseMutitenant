using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Fin de una membresía en el Asistente (E1a · A4): al dejar una organización se detienen los turnos en curso y se borran las
/// conversaciones de esa persona dentro de la organización, manteniendo el historial financiero que pertenece a la organización.
/// </summary>
internal sealed class AssistantMembershipEndParticipant(
    IMemberReader members,
    IAssistantConversationRepository conversations,
    IAssistantTurnRepository turns,
    AssistantConversationRemover remover,
    AssistantFileReleaseIssuer releases,
    ITenantContext tenant) : IMembershipEndParticipant
{
    public async Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (tenant.RequiredTenantId != context.TenantId)
            throw Invariant.Broken("The membership end needs the caller's tenant scope.");

        var userId = await members.FindUserIdAsync(context.MemberId, ct);
        if (userId is not { } ownerUserId) return;

        var owned = await conversations.ListByOwnerAsync(ownerUserId, Access.Business, ct);
        var released = false;
        foreach (var conversation in owned)
        {
            await turns.CancelConversationAsync(ownerUserId, Access.Business, conversation.Id, ct);
            if (await remover.RemoveAsync(conversation, Access.Business, ct)) released = true;
        }

        if (released) await releases.RequestAsync(ct);
    }
}
