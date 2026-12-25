using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Quita de WhatsApp lo que es de una cuenta eliminada, en la UoW y el alcance de cada paso de la baja: su nombre en lo que
/// escribió (respuestas y notas) y en lo que revisó, las conversaciones que tenía tomadas y sus vínculos con las copias de los mensajes.
/// </summary>
internal sealed class WhatsAppAccountDataRemover(IWhatsAppChatRepository chats, IPlatformWhatsAppChatRepository platformChats,
    IWhatsAppConversationLinkRepository links, IWhatsAppFlowSessionRepository flowSessions, WhatsAppWaitingNoticeTriggerIssuer waitingNotices,
    IWhatsAppAttentionRepository attention, IWhatsAppUnansweredTopicRepository topics)
{
    internal Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        chats.ListOrganizationIdsWithLocationsAsync(userId, ct);

    internal async Task ForgetOrganizationAuthorAsync(Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        // El mismo lock de la persona que «Pasar» (KAN-286): un pase en curso termina antes de esta lectura, y uno posterior
        // relee la membresía ya quitada y la rechaza. Así ningún chat queda tomado por la cuenta borrada.
        await chats.LockAssigneesAsync([userId], ct);
        var taken = await chats.ListTakenByAsync([userId], ct);
        foreach (var chat in taken) chat.Transfer(null, null, nowUtc);
        await waitingNotices.ScheduleForReleasedChatsAsync(platform: false, taken, ct);
        foreach (var message in await chats.ListAuthoredByAsync(userId, ct)) message.ForgetAuthor(userId);
        await attention.ClearAuthorAsync(userId, ct);
        await topics.ClearReviewerAsync(userId, ct);
        await chats.ClearReceivedLocationsAsync(userId, ct);
        foreach (var session in await flowSessions.ListInvolvingUserAsync(userId, ct)) session.ForgetUser(userId);
    }

    internal async Task ForgetPlatformAuthorAsync(Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        var taken = await platformChats.ListTakenByAsync(userId, ct);
        foreach (var chat in taken) chat.Transfer(null, null, nowUtc);
        await waitingNotices.ScheduleForReleasedChatsAsync(platform: true, taken, ct);
        foreach (var message in await platformChats.ListAuthoredByAsync(userId, ct)) message.ForgetAuthor(userId);
    }

    /// <summary>Sus vínculos desaparecen con sus copias: la organización ve otra vez la conversación sin vincular.</summary>
    internal async Task RemoveLinksAsync(Guid consumerTenantId, CancellationToken ct)
    {
        foreach (var link in await links.ListForConsumerAsync(consumerTenantId, ct)) links.Remove(link);
    }
}
