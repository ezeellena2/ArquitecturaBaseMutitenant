using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantTurnService(IWhatsAppChatRepository chats,
    WhatsAppAgentResolver resolver, IConversationAgent agent, WhatsAppAssistantTurnPolicy policy, WhatsAppConversationTurnBuilder turns,
    WhatsAppAssistantTurnWriter writer, IWhatsAppConversationAuthoringService authoring,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppAssistantTurnService> logger)
    : IWhatsAppAssistantTurnService
{
    public Task<Result> ConsumeAsync(RunWhatsAppAssistantTurn message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RunWhatsAppAssistantTurn", async () =>
        {
            if (await chats.FindForAssistantTurnAsync(message.ChatId, ct) is not { } chat || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message) ||
                !await policy.CanRunAsync(ct)) return Result.Success();

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var config = await resolver.ReadForBurstAsync(message.AgentId, ct);
            if (config.IsFailure || config.Value.Profile is null || !chat.IsWindowOpen(nowUtc) ||
                await turns.BuildAsync(chat, message, config.Value, nowUtc, ct) is not { } turn)
                return await FinishWithoutProposalAsync(message, ct);

            if (message.Manual)
            {
                var (preparedDraft, suggested) = await ExecuteWithFallbackAsync(chat, message, turn, agent.SuggestReplyAsync, ct);
                if (IsRetryable(suggested))
                    throw new InvalidOperationException("The assistant draft is still being processed.");
                return await StoreDraftAsync(message, suggested.IsSuccess ? suggested.Value : null, preparedDraft.Turn.AgentId, ct);
            }

            if (await authoring.TryApplyTurnAsync(message, turn, ct)) return Result.Success();
            var (prepared, proposed) = await ExecuteWithFallbackAsync(chat, message, turn, agent.ProposeAsync, ct);
            if (proposed.IsSuccess) return await StoreAsync(message, prepared, proposed.Value, null, ct);
            if (IsRetryable(proposed))
                throw new InvalidOperationException("The assistant turn is still being processed.");
            var reason = proposed.Error.Code == ConversationAgentErrors.MonthlyLimitReachedCode
                ? WhatsAppNeedsPersonReason.MonthlyLimit : WhatsAppNeedsPersonReason.AssistantFailed;
            return await StoreAsync(message, prepared, null, reason, ct);
        });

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
            FinishWithoutProposalAsync(message, ct));

    private Task<Result> FinishWithoutProposalAsync(RunWhatsAppAssistantTurn message, CancellationToken ct) => message.Manual
        ? StoreDraftAsync(message, null, null, ct) : StoreAsync(message, null, null, WhatsAppNeedsPersonReason.AssistantFailed, ct);

    private Task<Result> StoreDraftAsync(RunWhatsAppAssistantTurn message, string? draft, Guid? agentId, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (await chats.GetByIdForUpdateAsync(message.ChatId, token) is not { } chat || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message))
                return Result.Success();
            if (draft is not null && await policy.CanRunAsync(token) && chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime)
                && (agentId is not { } selected || await resolver.LockActiveAsync(selected, token)))
            {
                var config = await resolver.ReadStartedAsync(agentId, token);
                if (config.IsSuccess && config.Value.Profile is not null)
                    writer.SaveDraft(chat, message.MessageId, config.Value, draft, clock.GetUtcNow().UtcDateTime);
            }
            chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc, manual: true);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

    private Task<Result> StoreAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn? prepared,
        ConversationProposal? proposal, WhatsAppNeedsPersonReason? reason, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (await chats.GetByIdForUpdateAsync(message.ChatId, token) is not { } chat || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message) ||
                !await policy.CanRunAsync(token)) return Result.Success();

            var agentId = prepared is null ? message.AgentId : prepared.Turn.AgentId;
            if (agentId is { } selected && !await resolver.LockActiveAsync(selected, token))
            {
                // La baja llegó durante la llamada. Se descarta su respuesta y el mensaje siguiente vuelve a resolver su asistente.
                if (proposal is not null)
                {
                    chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
                    return Result.Success();
                }
                // Sin respuesta que descartar, el chat deriva igual, atribuido al principal y nunca al asistente dado de baja.
                agentId = null;
            }
            var config = await resolver.ReadStartedAsync(agentId, token);
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (reason is not null || config.IsFailure || prepared is null || proposal is null || !chat.IsWindowOpen(nowUtc))
                return await writer.HandoffAsync(chat, reason ?? WhatsAppNeedsPersonReason.AssistantFailed,
                    config.IsSuccess ? config.Value.Profile?.HandoffMessage : null, nowUtc, token,
                    agentId: config.IsSuccess ? config.Value.Identity?.Id : null);

            var saved = await writer.ApplyAsync(chat, prepared, proposal, config.Value, nowUtc, token);
            if (saved.IsSuccess) chat.CompleteAssistantBurst(message.MessageId, message.DueAtUtc);
            return saved;
        }, CommitPolicy.OnSuccess, ct);

}
