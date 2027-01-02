using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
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
    ILiveNoticeOutbox liveNotices, IAssistantTurnRepository turns, IAssistantTurnPlacesReader places, IAssistantOperationsReader? operations = null,
    IEnumerable<ILinkedPersonChannel>? channels = null)
{
    internal async Task<TimeSpan> TurnTimeoutAsync(CancellationToken ct) => operations is null ? options.Value.TurnTimeout
        : TimeSpan.FromSeconds((await operations.ReadAsync(ct)).TurnTimeoutSeconds);

    public TimeSpan LeaseDuration => options.Value.LeaseDuration;

    /// <summary>
    /// KAN-708: renueva el lease del turno si conserva su lugar (<see cref="KeepsPlaceAsync"/>); false si lo perdió, y entonces
    /// el lease queda vencido y la guardia lo vuelve a poner en espera.
    /// </summary>
    public async Task<bool> RenewAsync(AssistantTurnWork turn, DateTime nowUtc, CancellationToken ct)
    {
        if (!await KeepsPlaceAsync(turn, nowUtc, ct)) return false;
        turn.Renew(nowUtc, LeaseDuration);
        return true;
    }

    /// <summary>
    /// KAN-708: el reclamo del runner. Una reserva vencida no revive sola: vuelve a pasar por la admisión bajo los locks de
    /// lugar, o el reclamo se rechaza y el turno queda para la guardia, que lo pone en espera si no hay lugar.
    /// </summary>
    public async Task<bool> ClaimAsync(AssistantTurnWork turn, Guid lease, DateTime nowUtc, CancellationToken ct) =>
        await KeepsPlaceAsync(turn, nowUtc, ct) && turn.Claim(lease, nowUtc, LeaseDuration);

    /// <summary>
    /// KAN-708: un lease vivo conserva su lugar. Uno vencido ya no cuenta, y la admisión pudo darle el lugar a otra: antes de
    /// reclamarlo o renovarlo vuelve a pasar por la admisión, con los locks de sus lugares, como una reserva.
    /// </summary>
    public async Task<bool> KeepsPlaceAsync(AssistantTurnWork turn, DateTime nowUtc, CancellationToken ct)
    {
        if (turn.LeaseExpiresAtUtc > nowUtc || !AssistantTurnQueuePolicy.NeedsPlace(turn, nowUtc)) return true;
        var limits = await places.ReadTurnPlacesAsync(ct);
        var load = await turns.CountPlacesAsync(turn, nowUtc, lockPlaces: true, ct);
        return AssistantTurnQueuePolicy.Decide(load, limits, turn.Funding).Starts;
    }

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

    /// <summary>
    /// Avisa al canal por el que llegó la pregunta que ya terminó, en la transacción que la cierra. Sin la conversación, que la persona
    /// pudo borrar, o sin el canal no hay nada que entregar.
    /// </summary>
    internal async Task AnnounceAnswerAsync(AssistantTurnWork turn, CancellationToken ct)
    {
        if (turn is not { Channel: not null, OwnerUserId: { } owner, ScopeTenantId: { } tenant }
            || channels?.SingleOrDefault() is not { } channel
            || await turns.FindChannelQuestionAsync(owner, turn.Id, ct) is not { } question) return;
        await channel.AnswerReadyAsync(new(tenant, owner, question.Origin, question.Origin.MessageId, question.ConversationId, turn.Id), ct);
    }

    /// <summary>Antes de borrar una conversación, avisa al canal si en ese momento se contestaba una pregunta suya.</summary>
    internal async Task AnnounceRemovalAsync(AssistantConversation conversation, CancellationToken ct)
    {
        if (channels?.SingleOrDefault() is not { } channel
            || await turns.FindActiveAsync(conversation.OwnerUserId, conversation.Access, conversation.Id, ct) is not { } active
            || await turns.FindChannelQuestionAsync(conversation.OwnerUserId, active, ct) is not { } question) return;
        await channel.QuestionRemovedAsync(new(conversation.TenantId, conversation.OwnerUserId, question.Origin, question.Origin.MessageId,
            conversation.Id, active), ct);
    }

    internal async Task ScheduleChannelExpiryAsync(Guid turnId, CancellationToken ct)
    {
        var timeout = operations is null ? options.Value.TurnTimeout
            : TimeSpan.FromSeconds((await operations.ReadAsync(ct)).TurnTimeoutSeconds);
        await messageQueue.SendAsync(new ExecuteAssistantTurn(turnId), timeout, ct);
    }

    public void StageNotice(Guid userId, Guid turnId) =>
        liveNotices.Add(LiveNoticeAddress.User(userId), new LiveNotice(LiveNoticeKind.Assistant, turnId));
}
