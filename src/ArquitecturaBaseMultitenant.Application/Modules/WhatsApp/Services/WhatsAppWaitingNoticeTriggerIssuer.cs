using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Agenda en el outbox transaccional de PostgreSQL el disparo puntual de <see cref="CheckWhatsAppWaitingNotices"/> al cumplirse el
/// plazo <c>NotifyAfterMinutes</c> del equipo cuya bandeja tiene conversaciones sin tomar (enmienda 2026-12-08 a ADR 0076, KAN-472).
/// </summary>
internal sealed class WhatsAppWaitingNoticeTriggerIssuer(
    ITenantContext tenantContext,
    IWhatsAppTeamReader teams,
    IWhatsAppConversationReader conversations,
    IMessageQueue messageQueue,
    WhatsAppLiveNoticeIssuer liveNotices,
    TimeProvider clock)
{
    public async Task ScheduleForChangeAsync(bool platform, WhatsAppChatBase chat, Guid? previousTeamId,
        DateTime? previousWaitingSinceUtc, CancellationToken ct)
    {
        if (chat.TeamId == previousTeamId && chat.WaitingSinceUtc == previousWaitingSinceUtc)
        {
            return;
        }

        // Al salir de la espera, el consumidor vuelve a habilitar el aviso si el equipo quedó sin chats esperando.
        if (previousTeamId is not null && previousWaitingSinceUtc is not null &&
            (chat.TeamId != previousTeamId || chat.WaitingSinceUtc is null))
        {
            await ScheduleAtAsync(platform, clock.GetUtcNow().UtcDateTime, ct);
        }

        if (chat.TeamId is not { } teamId || chat.IsTaken || chat.WaitingSinceUtc is not { } waitingSinceUtc)
        {
            return;
        }

        var team = platform
            ? await teams.FindPlatformAsync(teamId, ct)
            : await teams.FindOrganizationAsync(teamId, ct);
        if (team?.NotifyAfterMinutes is not { } minutes)
        {
            return;
        }

        await ScheduleAtAsync(platform, waitingSinceUtc.AddMinutes(minutes), ct);
    }

    public async Task ScheduleForTeamAsync(bool platform, Guid teamId, int? notifyAfterMinutes, CancellationToken ct)
    {
        if (notifyAfterMinutes is not { } minutes)
        {
            return;
        }

        var waiting = (await conversations.ListWaitingAsync(platform, ct))
            .SingleOrDefault(row => row.TeamId == teamId);
        if (waiting is null)
        {
            return;
        }

        await ScheduleAtAsync(platform, waiting.OldestWaitingSinceUtc.AddMinutes(minutes), ct);
    }

    public async Task ScheduleForReleasedChatsAsync(bool platform, IReadOnlyCollection<WhatsAppChatBase> chats, CancellationToken ct)
    {
        if (platform)
        {
            foreach (var chat in chats) liveNotices.Platform(chat.Id);
        }
        else
        {
            await liveNotices.OrganizationAsync([.. chats.Select(chat => chat.Id)], ct);
        }

        // Las consultas sin seguimiento todavía ven la asignación anterior. Usá los chats modificados en esta transacción.
        var waitingByTeam = chats.Where(chat => chat.TeamId.HasValue && !chat.IsTaken && chat.WaitingSinceUtc.HasValue)
            .GroupBy(chat => chat.TeamId!.Value)
            .ToDictionary(group => group.Key, group => group.Min(chat => chat.WaitingSinceUtc!.Value));
        if (waitingByTeam.Count == 0)
        {
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var scheduledAtUtc = new HashSet<DateTime>();
        foreach (var team in await teams.ListNotifyingAsync(platform, ct))
        {
            if (team.NotifyAfterMinutes is not { } minutes || !waitingByTeam.TryGetValue(team.Id, out var waitingSinceUtc))
            {
                continue;
            }

            var dueAtUtc = waitingSinceUtc.AddMinutes(minutes);
            var targetUtc = dueAtUtc > nowUtc ? dueAtUtc : nowUtc;
            if (scheduledAtUtc.Add(targetUtc))
            {
                await ScheduleAtAsync(platform, targetUtc, ct);
            }
        }
    }

    private Task ScheduleAtAsync(bool platform, DateTime dueAtUtc, CancellationToken ct)
    {
        Guid? tenantId = null;
        if (!platform)
        {
            if (tenantContext.TenantId is not { } currentTenantId || currentTenantId == Guid.Empty)
            {
                return Task.CompletedTask;
            }

            tenantId = currentTenantId;
        }

        var message = new CheckWhatsAppWaitingNotices(tenantId);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return dueAtUtc > nowUtc
            ? messageQueue.SendAsync(message, dueAtUtc - nowUtc, ct)
            : messageQueue.SendAsync(message, ct);
    }
}
