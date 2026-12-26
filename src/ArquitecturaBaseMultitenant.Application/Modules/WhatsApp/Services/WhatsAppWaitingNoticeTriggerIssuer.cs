using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Agenda en el outbox transaccional de PostgreSQL el disparo puntual de <see cref="CheckWhatsAppWaitingNotices"/> al cumplirse el
/// plazo <c>NotifyAfterMinutes</c> del equipo cuya bandeja tiene conversaciones sin tomar (enmienda 2026-12-08 a ADR 0076, KAN-472).
/// Todo lo que cambia quién atiende un chat pasa por acá: el que empieza a esperar a una persona agenda su señal y el que deja de
/// esperar termina el período de su equipo si era el último (<see cref="WhatsAppWaitingNoticeWriter"/>).
/// </summary>
internal sealed class WhatsAppWaitingNoticeTriggerIssuer(
    ITenantContext tenantContext,
    IWhatsAppTeamReader teams,
    IWhatsAppConversationReader conversations,
    WhatsAppWaitingNoticeWriter notices,
    WhatsAppWaitingNoticePolicy policy,
    IMessageQueue messageQueue,
    WhatsAppLiveNoticeIssuer liveNotices,
    TimeProvider clock)
{
    /// <summary>La señal vence con el reloj de la base y se compara con el de la copia: sale apenas después del plazo, para no llegar antes.</summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(2);

    /// <summary>Con los relojes corridos por más que eso, una señal que vuelve enseguida daría vueltas hasta que llegue la hora.</summary>
    private static readonly TimeSpan MinimumDeferral = TimeSpan.FromSeconds(30);

    /// <summary>El chat de la organización cambió en esta transacción: lo avisa a las conexiones abiertas y mira su espera.</summary>
    public async Task PublishChangeAsync(WhatsAppChat chat, Guid? previousTeamId, DateTime? previousWaitingSinceUtc, CancellationToken ct)
    {
        await liveNotices.ChatAsync(chat, ct);
        await ScheduleForChangeAsync(platform: false, chat, previousTeamId, previousWaitingSinceUtc, ct);
    }

    public async Task ScheduleForChangeAsync(bool platform, WhatsAppChatBase chat, Guid? previousTeamId,
        DateTime? previousWaitingSinceUtc, CancellationToken ct)
    {
        if (chat.TeamId == previousTeamId && chat.WaitingSinceUtc == previousWaitingSinceUtc)
        {
            return;
        }

        if (chat is { TeamId: not null, WaitingSinceUtc: not null })
            await notices.EnterWaitAsync(platform, ct);

        var waitingSinceUtc = chat is { TeamId: not null, WaitingSinceUtc: not null }
            ? chat.WaitsForPersonSince(await policy.AssistantAttendsAsync(platform, ct))
            : null;
        if (previousTeamId is { } leftTeamId && previousWaitingSinceUtc is not null &&
            (chat.TeamId != leftTeamId || waitingSinceUtc is null))
        {
            await notices.CloseIfEmptyAsync(platform, leftTeamId, chat.Id, ct);
        }

        if (chat.TeamId is not { } teamId || waitingSinceUtc is not { } sinceUtc)
        {
            return;
        }

        var team = platform
            ? await teams.FindPlatformAsync(teamId, ct)
            : await teams.FindOrganizationAsync(teamId, ct);
        if (team?.NotifyAfterMinutes is { } minutes)
        {
            await SendAsync(new CheckWhatsAppWaitingNotices(TenantId(platform), teamId, sinceUtc), sinceUtc.AddMinutes(minutes), ct);
        }
    }

    /// <summary>El equipo se creó o se editó: prender o apagar el aviso termina el período, y los que ya esperan siguen el plazo nuevo.</summary>
    public async Task ScheduleForTeamAsync(bool platform, WhatsAppTeamChange change, int? notifyAfterMinutes, CancellationToken ct)
    {
        if (change.Before is null)
        {
            // Recién creado: todavía no tiene chats ni aviso.
            return;
        }

        await notices.ChangeTeamAsync(platform, ct);
        if (change.PreviousNotifyAfterMinutes.HasValue != notifyAfterMinutes.HasValue)
        {
            await notices.CloseAsync(platform, change.Id, ct);
        }

        if (notifyAfterMinutes is { } minutes &&
            (await conversations.ListWaitingAsync(platform, await policy.AssistantAttendsAsync(platform, ct), ct))
            .SingleOrDefault(row => row.TeamId == change.Id) is { } waiting)
        {
            await SendForTeamAsync(platform, change.Id, waiting.OldestWaitingSinceUtc, minutes, ct);
        }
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
        var released = chats.Where(chat => chat is { TeamId: not null, WaitingSinceUtc: not null }).ToArray();
        if (released.Length == 0)
        {
            return;
        }

        await notices.EnterWaitAsync(platform, ct);
        var assistantAttends = await policy.AssistantAttendsAsync(platform, ct);
        var waitingByTeam = released.Select(chat => (TeamId: chat.TeamId!.Value, SinceUtc: chat.WaitsForPersonSince(assistantAttends)))
            .Where(chat => chat.SinceUtc.HasValue)
            .GroupBy(chat => chat.TeamId)
            .ToDictionary(group => group.Key, group => group.Min(chat => chat.SinceUtc!.Value));
        if (waitingByTeam.Count == 0)
        {
            return;
        }

        foreach (var team in await teams.ListNotifyingAsync(platform, ct))
        {
            if (team.NotifyAfterMinutes is { } minutes && waitingByTeam.TryGetValue(team.Id, out var oldestUtc))
            {
                await SendForTeamAsync(platform, team.Id, oldestUtc, minutes, ct);
            }
        }
    }

    /// <summary>
    /// La señal llegó antes del plazo: lo alargaron, o atendieron al que esperaba hace más. Vuelve cuando vence lo que todavía cubre.
    /// </summary>
    public Task DeferAsync(CheckWhatsAppWaitingNotices signal, WhatsAppWaitingRow waiting, int notifyAfterMinutes, CancellationToken ct)
    {
        if (signal.Rearm)
            return SendForTeamAsync(signal.TenantId is null, waiting.TeamId, waiting.OldestWaitingSinceUtc, notifyAfterMinutes, ct);

        if (signal.NextCheckUtc(waiting.TeamId, waiting.OldestWaitingSinceUtc, notifyAfterMinutes) is not { } nextUtc)
        {
            return Task.CompletedTask;
        }

        var earliestUtc = clock.GetUtcNow().UtcDateTime + MinimumDeferral;
        return SendAsync(signal, nextUtc > earliestUtc ? nextUtc : earliestUtc, ct);
    }

    internal Task ReviewOrganizationAsync(bool rearm, CancellationToken ct) =>
        messageQueue.SendAsync(new CheckWhatsAppWaitingNotices(tenantContext.RequiredTenantId, Rearm: rearm), ct);

    /// <summary>El vencimiento del Asistente cuenta aunque falten meses. Una copia adelantada puede entregar la señal antes.</summary>
    internal Task ScheduleExpiryAsync(DateTime expiresAtUtc, CancellationToken ct)
    {
        var earliestUtc = clock.GetUtcNow().UtcDateTime + MinimumDeferral;
        var expiry = new CheckWhatsAppWaitingNotices(tenantContext.RequiredTenantId, Rearm: true, AssistantExpiryUtc: expiresAtUtc);
        return SendAsync(expiry, expiresAtUtc > earliestUtc ? expiresAtUtc : earliestUtc, ct);
    }

    private Task SendForTeamAsync(bool platform, Guid teamId, DateTime oldestUtc, int minutes, CancellationToken ct) =>
        SendAsync(new CheckWhatsAppWaitingNotices(TenantId(platform), teamId, clock.GetUtcNow().UtcDateTime, CoversTeam: true),
            oldestUtc.AddMinutes(minutes), ct);

    private Guid? TenantId(bool platform) => platform ? null : tenantContext.RequiredTenantId;

    private Task SendAsync(CheckWhatsAppWaitingNotices message, DateTime dueAtUtc, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return dueAtUtc > nowUtc
            ? messageQueue.SendAsync(message, dueAtUtc - nowUtc + ClockMargin, ct)
            : messageQueue.SendAsync(message, ct);
    }
}
