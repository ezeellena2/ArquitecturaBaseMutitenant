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
/// su reintento en el chat, y al agotarse se deriva a una persona. Cada chat tiene a lo sumo una ráfaga, y su escritura final
/// relee el chat bajo su lock: un chat se contesta en orden y una ráfaga, una sola vez.
/// </summary>
internal sealed class WhatsAppAssistantTurnService(IWhatsAppChatRepository chats,
    WhatsAppAgentResolver resolver, IConversationAgent agent, WhatsAppAssistantTurnPolicy policy, WhatsAppConversationTurnBuilder turns,
    WhatsAppAssistantTurnWriter writer, IWhatsAppConversationAuthoringService authoring, OrganizationTurnIssuer issuer,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppAssistantTurnService> logger)
    : IWhatsAppAssistantTurnService
{
    public Task<Result> ConsumeAsync(RunWhatsAppAssistantTurn message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RunWhatsAppAssistantTurn", async () =>
            await RunBurstAsync(message, park: false, ct) ?? throw new InvalidOperationException("The assistant turn is still being processed."));

    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ClaimWhatsAppAssistantBurst", async () =>
        {
            if (policy.OrganizationInScope() is null) return null;
            var claimed = await unitOfWork.ExecuteInTransactionAsync(async c => Result.Success(
                await chats.ClaimNextDueAsync(WhatsAppTurnItemKind.AssistantBurst, nowUtc, claimedUntilUtc, c)), CommitPolicy.OnSuccess, ct);
            return claimed.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(RunWhatsAppAssistantTurns turn, OrganizationTurnItem item, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "RunWhatsAppAssistantTurns", async () =>
        {
            if (await CurrentBurstAsync(turn, item, dueOnly: true, ct) is not { } burst) return OrganizationTurnItemOutcome.Done;
            // Una regla que no dejó escribir cuenta como reintento: al agotarse, el chat se deriva y la ráfaga termina. Si la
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
            // Sin más esperas, como el abandono del sobre: el chat se deriva a una persona y la ráfaga termina, en una sola
            // transacción. La derivación no tiene reglas que la frenen (siempre devuelve éxito; un bug lanza), así que la
            // ráfaga nunca vuelve a llamar a la IA sin fin.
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
                async t => policy.Owns(turn) ? await chats.FindNextDueAtUtcAsync(WhatsAppTurnItemKind.AssistantBurst, t) : null,
                (id, lane) => turn with { TurnId = id, Lane = lane }, c),
                CommitPolicy.OnSuccess, ct));
            return send.Delay;
        });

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
        if (await chats.FindForAssistantTurnAsync(message.ChatId, ct) is not { } chat || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message) ||
            !await policy.CanRunAsync(ct)) return await ParkAsync(message, park, ct);

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var config = await resolver.ReadForBurstAsync(message.AgentId, ct);
        if (config.IsFailure || config.Value.Profile is null || !chat.IsWindowOpen(nowUtc) ||
            await turns.BuildAsync(chat, message, config.Value, nowUtc, ct) is not { } turn)
            return await FinishWithoutProposalAsync(message, park, ct);

        if (message.Manual)
        {
            var (preparedDraft, suggested) = await ExecuteWithFallbackAsync(chat, message, turn, agent.SuggestReplyAsync, ct);
            if (IsRetryable(suggested)) return null;
            return await StoreDraftAsync(message, suggested.IsSuccess ? suggested.Value : null, preparedDraft.Turn.AgentId, park, ct);
        }

        if (await authoring.TryApplyTurnAsync(message, turn, ct)) return await ParkAsync(message, park, ct);
        var (prepared, proposed) = await ExecuteWithFallbackAsync(chat, message, turn, agent.ProposeAsync, ct);
        if (proposed.IsSuccess) return await StoreAsync(message, prepared, proposed.Value, null, park, ct);
        if (IsRetryable(proposed)) return null;
        if (proposed.Error.Code == ConversationAgentErrors.NoActionCode)
            return await StoreAsync(message, prepared, null, null, park, ct);
        var reason = proposed.Error.Code == ConversationAgentErrors.MonthlyLimitReachedCode
            ? WhatsAppNeedsPersonReason.MonthlyLimit : WhatsAppNeedsPersonReason.AssistantFailed;
        return await StoreAsync(message, prepared, null, reason, park, ct);
    }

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

    private Task<Result> FinishWithoutProposalAsync(RunWhatsAppAssistantTurn message, bool park, CancellationToken ct) => message.Manual
        ? StoreDraftAsync(message, null, null, park, ct)
        : StoreAsync(message, null, null, WhatsAppNeedsPersonReason.AssistantFailed, park, ct);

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

    private Task<Result> StoreDraftAsync(RunWhatsAppAssistantTurn message, string? draft, Guid? agentId, bool park, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
            ParkUnanswered(message, park, await StoreDraftInTransactionAsync(message, draft, agentId, token)), CommitPolicy.OnSuccess, ct);

    private async Task<(Result Result, WhatsAppChat? Chat)> StoreDraftInTransactionAsync(RunWhatsAppAssistantTurn message,
        string? draft, Guid? agentId, CancellationToken token)
    {
        var chat = await chats.GetByIdForUpdateAsync(message.ChatId, token);
        if (chat is null || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message))
            return (Result.Success(), chat);
        if (draft is not null && await policy.CanRunAsync(token) && chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime)
            && (agentId is not { } selected || await resolver.LockActiveAsync(selected, token)))
        {
            var config = await resolver.ReadStartedAsync(agentId, token);
            if (config.IsSuccess && config.Value.Profile is not null)
                writer.SaveDraft(chat, message.MessageId, config.Value, draft, clock.GetUtcNow().UtcDateTime);
        }
        chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc, manual: true);
        return (Result.Success(), chat);
    }

    private Task<Result> StoreAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn? prepared,
        ConversationProposal? proposal, WhatsAppNeedsPersonReason? reason, bool park, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
            ParkUnanswered(message, park, await StoreInTransactionAsync(message, prepared, proposal, reason, token)),
            CommitPolicy.OnSuccess, ct);

    private async Task<(Result Result, WhatsAppChat? Chat)> StoreInTransactionAsync(RunWhatsAppAssistantTurn message,
        WhatsAppPreparedConversationTurn? prepared, ConversationProposal? proposal, WhatsAppNeedsPersonReason? reason,
        CancellationToken token)
    {
        var chat = await chats.GetByIdForUpdateAsync(message.ChatId, token);
        if (chat is null || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message) || !await policy.CanRunAsync(token))
            return (Result.Success(), chat);

        if (proposal is null && reason is null)
        {
            chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
            return (Result.Success(), chat);
        }

        var agentId = prepared is null ? message.AgentId : prepared.Turn.AgentId;
        if (agentId is { } selected && !await resolver.LockActiveAsync(selected, token))
        {
            // La baja llegó durante la llamada. Se descarta su respuesta y el mensaje siguiente vuelve a resolver su asistente.
            if (proposal is not null)
            {
                chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
                return (Result.Success(), chat);
            }
            // Sin respuesta que descartar, el chat deriva igual, atribuido al principal y nunca al asistente dado de baja.
            agentId = null;
        }
        var config = await resolver.ReadStartedAsync(agentId, token);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (reason is not null || config.IsFailure || prepared is null || proposal is null || !chat.IsWindowOpen(nowUtc))
            return (await writer.HandoffAsync(chat, reason ?? WhatsAppNeedsPersonReason.AssistantFailed,
                config.IsSuccess ? config.Value.Profile?.HandoffMessage : null, nowUtc, token,
                agentId: config.IsSuccess ? config.Value.Identity?.Id : null), chat);

        var saved = await writer.ApplyAsync(chat, prepared, proposal, config.Value, nowUtc, token);
        if (saved.IsSuccess) chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
        return (saved, chat);
    }

}
