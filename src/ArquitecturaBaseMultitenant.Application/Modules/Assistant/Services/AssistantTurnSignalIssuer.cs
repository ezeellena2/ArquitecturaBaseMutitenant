using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Encola los turnos y sus guardias durables y registra las invalidaciones de la sesión que los inició.</summary>
internal sealed class AssistantTurnSignalIssuer(IMessageQueue messageQueue, IOptions<AssistantOptions> options,
    ILiveNoticeOutbox liveNotices)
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

    internal Task ScheduleChannelExpiryAsync(Guid turnId, CancellationToken ct) =>
        messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), options.Value.TurnTimeout, ct);

    public void StageNotice(Guid userId, Guid turnId) =>
        liveNotices.Add(LiveNoticeAddress.User(userId), new LiveNotice(LiveNoticeKind.Assistant, turnId));
}
