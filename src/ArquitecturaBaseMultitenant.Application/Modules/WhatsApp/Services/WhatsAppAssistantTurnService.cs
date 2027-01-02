using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Contesta la ráfaga de un chat. Como trabajo del turno del asistente de cada organización (ADR 0080): reclama de a un chat
/// con su ráfaga vencida, la arma con lo que dice el chat en ese momento y la contesta; si la IA pide esperar, la ráfaga anota
/// su reintento en el chat, y al agotarse ofrece ayuda sin otra inferencia. Cada chat tiene a lo sumo una ráfaga, y su escritura final
/// relee el chat bajo su lock: un chat se contesta en orden y una ráfaga, una sola vez.
/// </summary>
internal sealed class WhatsAppAssistantTurnService(IWhatsAppChatRepository chats,
    WhatsAppAgentResolver resolver, IConversationAgent agent, WhatsAppAssistantTurnPolicy policy, WhatsAppConversationTurnBuilder turns,
    WhatsAppAssistantTurnWriter writer, WhatsAppEmployeeRequestRequester employees, OrganizationTurnIssuer issuer,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppAssistantTurnService> logger)
    : IWhatsAppAssistantTurnService
{
    public Task<Result> ConsumeAsync(RunWhatsAppAssistantTurn message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RunWhatsAppAssistantTurn", async () =>
            await RunBurstAsync(message, park: false, ct) ?? throw new InvalidOperationException("The assistant turn is still being processed."));

    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ClaimWhatsAppAssistantBurst", async () =>
        {
            if (policy.OrganizationInScope() is null || policy.IsPaused) return null;
            var claimed = await unitOfWork.ExecuteInTransactionAsync(async c => Result.Success(
                await chats.ClaimNextDueAsync(WhatsAppTurnItemKind.AssistantBurst, nowUtc, claimedUntilUtc, c)), CommitPolicy.OnSuccess, ct);
            return claimed.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(RunWhatsAppAssistantTurns turn, OrganizationTurnItem item, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "RunWhatsAppAssistantTurns", async () =>
        {
            if (await CurrentBurstAsync(turn, item, dueOnly: true, ct) is not { } burst) return OrganizationTurnItemOutcome.Done;
            // Una regla que no dejó escribir cuenta como reintento. Al agotarse se cierra sin derivar. Si la
            // ráfaga sigue igual en el chat, no había nada que contestar: deja de vencer en la misma transacción que la atendió,
            // así el turno no vuelve a ella.
            return await RunBurstAsync(burst, park: true, ct) is { IsSuccess: true }
                ? OrganizationTurnItemOutcome.Done
                : OrganizationTurnItemOutcome.RetryLater;
        });

    public Task RecordRetryAsync(RunWhatsAppAssistantTurns turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc,
        CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RetryWhatsAppAssistantBurst", async () =>
        {
            // Agotados los intentos, el aviso local y el cierre de la ráfaga comparten la transacción.
            if (nextAttemptAtUtc is null)
            {
                return await CurrentBurstAsync(turn, item, dueOnly: false, ct) is { } burst
                    ? await FinishWithoutProposalAsync(burst, park: false, ct)
                    : Result.Success();
            }

            return await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                if (policy.Owns(turn) && item is { Version: { } messageId, VersionAtUtc: { } dueAtUtc }
                    && await chats.GetByIdForUpdateAsync(item.Id, c) is { } chat)
                    chat.ScheduleAssistantBurstRetry(messageId, dueAtUtc, nextAttemptAtUtc.Value);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<TimeSpan?> RequeueIfPendingAsync(RunWhatsAppAssistantTurns turn, Guid turnId, Func<DateTime, TimeSpan> delayUntil, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "RequeueWhatsAppAssistantTurns", async () =>
        {
            await using var send = issuer.Begin<RunWhatsAppAssistantTurns>();
            send.Settle(await unitOfWork.ExecuteInTransactionAsync(c => send.RequeueAsync(turn, turnId, delayUntil,
                async t => policy.Owns(turn) ? NextPass(await chats.FindNextDueAtUtcAsync(WhatsAppTurnItemKind.AssistantBurst, t)) : null,
                (id, lane) => turn with { TurnId = id, Lane = lane }, c),
                CommitPolicy.OnSuccess, ct));
            return send.Delay;
        });

    private DateTime? NextPass(DateTime? dueAtUtc)
    {
        if (dueAtUtc is not { } due || !policy.IsPaused) return dueAtUtc;
        var resumeAtUtc = clock.GetUtcNow().UtcDateTime + WhatsAppAssistantTurnPolicy.PauseDelay;
        return due > resumeAtUtc ? due : resumeAtUtc;
    }

    public Task<Result> ResumeTurnAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ResumeWhatsAppAssistantTurns", async () =>
        {
            await using var send = issuer.Begin<RunWhatsAppAssistantTurns>();
            return send.Settle(await unitOfWork.ExecuteInTransactionAsync(c => send.ResumeAsync(
                policy.OrganizationInScope() is { } organization ? (id, lane) => new RunWhatsAppAssistantTurns(organization, id, lane) : null, c),
                CommitPolicy.OnSuccess, ct));
        });

    /// <summary>
    /// La ráfaga que el turno reclamó, con el asistente que le toca hoy; null si ya no tiene, si llegó otro mensaje y la
    /// ráfaga es otra (sigue con sus propios intentos y su vencimiento) o, con <paramref name="dueOnly"/>, si un mensaje nuevo
    /// la corrió para más tarde (vuelve a vencer sola). Las escrituras vuelven a comprobarla bajo el lock del chat.
    /// </summary>
    private async Task<RunWhatsAppAssistantTurn?> CurrentBurstAsync(RunWhatsAppAssistantTurns turn, OrganizationTurnItem item,
        bool dueOnly, CancellationToken ct)
    {
        if (!policy.Owns(turn) || await chats.FindForAssistantTurnAsync(item.Id, ct) is not
            { AssistantBurstMessageId: { } messageId, TurnDueAtUtc: { } dueAtUtc } chat
            || dueOnly && dueAtUtc > clock.GetUtcNow().UtcDateTime
            || item is { Version: { } claimed, VersionAtUtc: { } claimedDueAtUtc } && !chat.HoldsAssistantBurst(claimed, claimedDueAtUtc))
            return null;
        return new RunWhatsAppAssistantTurn(turn.TenantId, chat.Id, messageId, dueAtUtc, chat.AttentionMode == WhatsAppAttentionMode.Person)
        {
            AgentId = await resolver.ChooseAsync(chat, ct),
        };
    }

    /// <summary>
    /// Contesta la ráfaga; null si la IA pide esperar y hay que reintentarla más tarde. Con <paramref name="park"/> (el turno),
    /// la ráfaga que sigue igual en el chat después de atenderla deja de vencer, en la misma transacción que la atendió.
    /// </summary>
    private async Task<Result?> RunBurstAsync(RunWhatsAppAssistantTurn message, bool park, CancellationToken ct)
    {
        if (policy.IsPaused) return null;
        if (await CurrentChatAsync(message, ct) is not { } chat) return await ParkAsync(message, park, ct);
        if (await employees.TryAskAsync(chat, message, ct)) return await ParkAsync(message, park, ct);
        if (await PrepareAsync(chat, message, ct) is not { } turn)
            return message.Manual
                ? await StoreDraftAsync(message, null, null, park, ct)
                : await StoreAsync(message, null, null, null, park, ct);

        if (message.Manual)
        {
            var (preparedDraft, suggested) = await ExecuteWithFallbackAsync(chat, message, turn, agent.SuggestReplyAsync, ct);
            if (IsRetryable(suggested)) return null;
            return await StoreDraftAsync(message, suggested.IsSuccess ? suggested.Value : null, preparedDraft, park, ct);
        }

        return await RespondAsync(chat, message, turn, park, ct);
    }

    private async Task<WhatsAppChat?> CurrentChatAsync(RunWhatsAppAssistantTurn message, CancellationToken ct)
    {
        var chat = await chats.FindForAssistantTurnAsync(message.ChatId, ct);
        return chat is not null && WhatsAppAssistantTurnPolicy.IsCurrent(chat, message) && await policy.CanRunAsync(ct) ? chat : null;
    }

    private async Task<WhatsAppPreparedConversationTurn?> PrepareAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn message, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!chat.IsWindowOpen(nowUtc)) return null;
        var config = await resolver.ReadForBurstAsync(message.AgentId, ct);
        return config.IsSuccess && config.Value.Profile is not null
            ? await turns.BuildAsync(chat, message, config.Value, nowUtc, ct) : null;
    }

    private async Task<Result?> RespondAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn message,
        WhatsAppPreparedConversationTurn turn, bool park, CancellationToken ct)
    {
        // Solo cuenta el mensaje que disparó este turno. No tomar un saludo del historial ni tapar una consulta pendiente.
        var trigger = turn.Turn.Messages.Last(item => item.Id == message.MessageId);
        var requestsPerson = RequestsPerson(trigger);
        if (requestsPerson && !WhatsAppGuidancePolicy.IsCompound(trigger.Text))
            return await StoreAsync(message, turn, HumanRequest(), null, park, ct);
        if (trigger.Kind == ConversationInputKind.Text && WhatsAppGuidancePolicy.IsGreeting(trigger.Text) &&
            !turn.Turn.Messages.Any(item => item.IsIncoming && item.Id != trigger.Id && item.AtUtc >= chat.AssistantBurstStartedAtUtc))
            return await StoreAsync(message, turn, null, null, park, ct);

        if (!requestsPerson && await employees.TryAuthorAsync(message, turn, ct)) return await ParkAsync(message, park, ct);
        var (prepared, proposed) = await ExecuteWithFallbackAsync(chat, message, turn, agent.ProposeAsync, ct);
        // El pedido lo hizo la persona. También prevalece si la propuesta mixta se descartó o sigue en curso.
        if (requestsPerson)
            return await StoreAsync(message, prepared, HumanRequest(), null, park, ct);
        if (IsRetryable(proposed)) return null;
        if (proposed.IsFailure && proposed.Error.Code == ConversationAgentErrors.NoActionCode)
            return await StoreAsync(message, null, null, null, park, ct);

        if (proposed.IsSuccess) return await StoreAsync(message, prepared, proposed.Value, null, park, ct);
        var reason = proposed.Error.Code == ConversationAgentErrors.MonthlyLimitReachedCode
            ? WhatsAppNeedsPersonReason.MonthlyLimit : WhatsAppNeedsPersonReason.AssistantFailed;
        return await StoreAsync(message, prepared, null, reason, park, ct);
    }

    private static bool RequestsPerson(ConversationTurnMessage trigger) =>
        trigger is { IsIncoming: true, Kind: ConversationInputKind.Text } && ConversationCasePolicy.RequestsPerson(trigger.Text);

    private static ConversationProposal HumanRequest() => new([new(null, ConversationActionKind.Handoff, null, null, null, [], [])]);

    private async Task<(WhatsAppPreparedConversationTurn Prepared, Result<T> Outcome)> ExecuteWithFallbackAsync<T>(
        WhatsAppChat chat, RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn prepared,
        Func<ConversationTurn, CancellationToken, Task<Result<T>>> execute, CancellationToken ct)
    {
        var outcome = await execute(prepared.Turn, ct);
        if (prepared.Turn.AgentId is not { } selected || outcome.IsSuccess || outcome.Error.Code != ConversationAgentErrors.NotFoundCode)
            return (prepared, outcome);

        // El canal puede confirmar la baja al releer el agente antes de admitir la llamada. El turno conserva su ID y su ledger.
        var primary = await resolver.ReadStartedAsync(null, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (primary.IsFailure || primary.Value.Profile is null || primary.Value.Identity?.Id == selected || !chat.IsWindowOpen(nowUtc)
            || !await policy.CanRunAsync(ct) || await turns.BuildAsync(chat, message, primary.Value, nowUtc, ct) is not { } fallback)
            return (prepared, outcome);

        return (fallback, await execute(fallback.Turn, ct));
    }

    private static bool IsRetryable<T>(Result<T> result) => result.IsFailure && result.Error.Code == ConversationAgentErrors.RetryableCode;

    public async Task GiveUpAsync(RunWhatsAppAssistantTurn message, CancellationToken ct) =>
        await OperationLog.RunAsync(logger, clock, "GiveUpWhatsAppAssistantTurn", () =>
            FinishWithoutProposalAsync(message, park: false, ct));

    private async Task<Result> FinishWithoutProposalAsync(RunWhatsAppAssistantTurn message, bool park, CancellationToken ct)
    {
        if (message.Manual) return await StoreDraftAsync(message, null, null, park, ct);

        // Al agotar se relee el turno vigente y se conserva el mismo catálogo, sin volver a invocar al modelo.
        if (await CurrentChatAsync(message, ct) is { } chat && await PrepareAsync(chat, message, ct) is { } turn
            && RequestsPerson(turn.Turn.Messages.Last(item => item.Id == message.MessageId)))
            return await StoreAsync(message, turn, HumanRequest(), null, park, ct);
        return await StoreAsync(message, null, null, WhatsAppNeedsPersonReason.AssistantFailed, park, ct);
    }

    /// <summary>Con <paramref name="park"/>, deja de vencer la ráfaga que el turno atendió sin escribir nada.</summary>
    private Task<Result> ParkAsync(RunWhatsAppAssistantTurn burst, bool park, CancellationToken ct) => park
        ? unitOfWork.ExecuteInTransactionAsync(async c =>
            ParkUnanswered(burst, park, (Result.Success(), await chats.GetByIdForUpdateAsync(burst.ChatId, c))), CommitPolicy.OnSuccess, ct)
        : Task.FromResult(Result.Success());

    /// <summary>
    /// Dentro de la transacción que atendió la ráfaga, con el chat que ya tiene bloqueado: si la ráfaga quedó igual, no había
    /// nada que contestar y deja de vencer, así el turno no vuelve a ella. Una escritura que falló no estaciona nada: el turno
    /// la reintenta.
    /// </summary>
    private static Result ParkUnanswered(RunWhatsAppAssistantTurn burst, bool park, (Result Result, WhatsAppChat? Chat) stored)
    {
        if (park && stored.Result.IsSuccess && stored.Chat is { } chat
            && chat.IsAssistantBurstCurrent(burst.MessageId, burst.DueAtUtc, burst.Manual))
            chat.ParkAssistantBurst();
        return stored.Result;
    }

    private Task<Result> StoreDraftAsync(RunWhatsAppAssistantTurn message, string? draft, WhatsAppPreparedConversationTurn? prepared,
        bool park, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
            ParkUnanswered(message, park, await StoreDraftInTransactionAsync(message, draft, prepared, token)), CommitPolicy.OnSuccess, ct);

    private async Task<(Result Result, WhatsAppChat? Chat)> StoreDraftInTransactionAsync(RunWhatsAppAssistantTurn message,
        string? draft, WhatsAppPreparedConversationTurn? prepared, CancellationToken token)
    {
        var chat = await chats.GetByIdForUpdateAsync(message.ChatId, token);
        if (chat is null || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message))
            return (Result.Success(), chat);
        var agentId = prepared?.Turn.AgentId;
        if (draft is not null && await policy.CanRunAsync(token) && chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime)
            && (agentId is not { } selected || await resolver.LockActiveAsync(selected, token)))
        {
            var config = await resolver.ReadStartedAsync(agentId, token);
            if (config.IsSuccess && config.Value.Profile is not null && await turns.IsCurrentAsync(chat, prepared, config.Value, token))
                writer.SaveDraft(chat, message.MessageId, config.Value, draft, clock.GetUtcNow().UtcDateTime);
        }
        chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc, manual: true);
        return (Result.Success(), chat);
    }

    private Task<Result> StoreAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn? prepared,
        ConversationProposal? proposal, WhatsAppNeedsPersonReason? reason, bool park, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            // El corte empezó mientras el asistente pensaba: la ráfaga se reintenta al volver.
            if (policy.IsPaused) return Result.Failure(WhatsAppErrors.ConversationReadOnly);
            return ParkUnanswered(message, park, await StoreInTransactionAsync(message, prepared, proposal, reason, token));
        },
            CommitPolicy.OnSuccess, ct);

    private async Task<(Result Result, WhatsAppChat? Chat)> StoreInTransactionAsync(RunWhatsAppAssistantTurn message,
        WhatsAppPreparedConversationTurn? prepared, ConversationProposal? proposal, WhatsAppNeedsPersonReason? reason,
        CancellationToken token)
    {
        var chat = await chats.GetByIdForUpdateAsync(message.ChatId, token);
        if (chat is null || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message))
            return (Result.Success(), chat);

        // Tras un corte puede llegar con las 24 horas vencidas. Sin esto el chat quedaría sin contestar y sin que nadie lo vea.
        if (!chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime)) await writer.RestoreExpiredAsync(chat, message.MessageId, token);

        // Sin turno ni motivo de fallo no hay nada que emitir (incluido un descarte de oferta mixta).
        if ((prepared is null && reason is null) || !await policy.CanRunAsync(token))
        {
            chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
            return (Result.Success(), chat);
        }

        var agentId = prepared is null ? message.AgentId : prepared.Turn.AgentId;
        if (agentId is { } selected && !await resolver.LockActiveAsync(selected, token))
        {
            // Solo el cierre sin propuesta puede usar la configuración del principal al retirarse el secundario.
            if (prepared is not null)
            {
                chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
                return (Result.Success(), chat);
            }
            agentId = null;
        }
        var config = await resolver.ReadStartedAsync(agentId, token);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var saved = Result.Success();
        if (config.IsSuccess && config.Value.Profile is not null && chat.IsWindowOpen(nowUtc) &&
            await turns.IsCurrentAsync(chat, prepared, config.Value, token))
            saved = proposal is not null && prepared is not null
                ? await writer.ApplyAsync(chat, prepared, proposal, config.Value, nowUtc, token)
                : await writer.GuideAsync(chat, message.MessageId, config.Value, reason, nowUtc, token);
        if (saved.IsSuccess) chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
        return (saved, chat);
    }

}
