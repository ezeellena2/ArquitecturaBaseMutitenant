using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Encola los turnos y sus guardias durables y registra las invalidaciones de la sesión que los inició.</summary>
internal sealed class AssistantTurnSignalIssuer(IMessageQueue messageQueue, IOptions<AssistantOptions> options,
    ILiveNoticeOutbox liveNotices, IAssistantTurnRepository turns, IAssistantTurnPlacesReader places)
{
    public TimeSpan LeaseDuration => options.Value.LeaseDuration;

    public async Task EnqueueAsync(Guid turnId, Guid userId, CancellationToken ct)
    {
        await messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), ct);
        StageNotice(userId, turnId);
    }

    /// <summary>
    /// La guardia del lease, una sola viva por turno (KAN-709): se agenda al reclamarlo, no en cada latido, y al despertar con
    /// el lease todavía vivo la reserva la vuelve a agendar para su nuevo vencimiento.
    /// </summary>
    public Task ScheduleGuardAsync(Guid turnId, CancellationToken ct) => ScheduleGuardAsync(turnId, LeaseDuration, ct);

    public Task ScheduleGuardAsync(Guid turnId, TimeSpan delay, CancellationToken ct) =>
        messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), delay, ct);

    /// <summary>
    /// KAN-708: la consulta que terminó deja su lugar a la que espera en su organización y, con la clave de Plataforma, a la que
    /// espera en cualquiera. Despertar es exclusivo: la fila se toma con <c>FOR UPDATE SKIP LOCKED</c> y deja de figurar en
    /// espera, así dos que terminan a la vez despiertan a dos distintas y ninguna recibe dos sobres (la guardia única de KAN-709).
    /// </summary>
    public async Task WakeAfterFinishAsync(AssistantTurnWork turn, DateTime nowUtc, CancellationToken ct)
    {
        if (turn.ChannelId is not null) return;
        var platformKey = turn.Funding == AssistantKeyFunding.PlatformKey;
        await turns.LockPlacesAsync(turn.ScopeTenantId, platformKey, ct);
        await WakeNextAsync(turn, true, platformKey, nowUtc, ct);
    }

    /// <summary>KAN-708: la que empezó con lugar de sobra despierta a la que sigue, así no queda un lugar libre sin usar.</summary>
    public Task WakeAfterStartAsync(AssistantTurnWork turn, AssistantTurnPlace place, DateTime nowUtc, CancellationToken ct) =>
        WakeNextAsync(turn, place.OrganizationRoom, place.PlatformKeyRoom, nowUtc, ct);

    /// <summary>KAN-708: la que se detiene mientras espera su lugar no corre en ninguna copia: se despierta para cerrarse ya.</summary>
    public async Task WakeStoppedAsync(AssistantTurnWork turn, DateTime nowUtc, CancellationToken ct)
    {
        if (turn.QueuedAtUtc is null) return;
        turn.Wake(nowUtc);
        await messageQueue.SendAsync(new ExecuteAssistantTurn(turn.Id), ct);
    }

    private async Task WakeNextAsync(AssistantTurnWork turn, bool organization, bool platformKey, DateTime nowUtc, CancellationToken ct)
    {
        List<Guid> woken = [turn.Id];
        if (organization && await turns.LockNextQueuedAsync(turn.ScopeTenantId, woken, ct) is { } next)
        {
            next.Wake(nowUtc);
            woken.Add(next.Id);
            await messageQueue.SendAsync(new ExecuteAssistantTurn(next.Id), ct);
        }
        if (platformKey && await turns.LockNextPlatformKeyQueuedAsync(woken,
                (await places.ReadTurnPlacesAsync(ct)).PerOrganization, nowUtc, ct) is { } other)
        {
            other.Wake(nowUtc);
            await messageQueue.SendAsync(new ExecuteAssistantTurn(other.Id), ct);
        }
    }

    internal Task ScheduleChannelExpiryAsync(Guid turnId, CancellationToken ct) =>
        messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), options.Value.TurnTimeout, ct);

    public void StageNotice(Guid userId, Guid turnId) =>
        liveNotices.Add(LiveNoticeAddress.User(userId), new LiveNotice(LiveNoticeKind.Assistant, turnId));
}
