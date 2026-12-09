using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Agenda en el outbox transaccional de Wolverine el disparo puntual de <see cref="CheckWhatsAppWaitingNotices"/> al cumplirse el
/// plazo <c>NotifyAfterMinutes</c> del equipo cuya bandeja tiene conversaciones sin tomar (enmienda 2026-12-08 a ADR 0076, KAN-472).
/// </summary>
internal sealed class WhatsAppWaitingNoticeTriggerIssuer(
    ITenantContext tenantContext,
    IWhatsAppTeamReader teams,
    IWhatsAppConversationReader conversations,
    IMessageQueue messageQueue,
    TimeProvider clock)
{
    public async Task ScheduleForChatAsync(bool platform, WhatsAppChatBase chat, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chat);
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

    public async Task ScheduleDueForScopeAsync(bool platform, CancellationToken ct)
    {
        var notifyingTeams = await teams.ListNotifyingAsync(platform, ct);
        if (notifyingTeams.Count == 0)
        {
            return;
        }

        var waitingByTeam = (await conversations.ListWaitingAsync(platform, ct)).ToDictionary(row => row.TeamId);
        DateTime? earliestDueAtUtc = null;
        foreach (var team in notifyingTeams)
        {
            if (team.NotifyAfterMinutes is not { } minutes || !waitingByTeam.TryGetValue(team.Id, out var row))
            {
                continue;
            }

            var dueAtUtc = row.OldestWaitingSinceUtc.AddMinutes(minutes);
            if (earliestDueAtUtc is null || dueAtUtc < earliestDueAtUtc.Value)
            {
                earliestDueAtUtc = dueAtUtc;
            }
        }

        if (earliestDueAtUtc is { } targetUtc)
        {
            await ScheduleAtAsync(platform, targetUtc, ct);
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
