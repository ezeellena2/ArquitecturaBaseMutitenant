using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Ejecuta una sola llamada por turno o recupera su resultado autenticado, sin repetir el gasto.</summary>
internal sealed class AssistantChannelExecutionRequester(AssistantChannelModelPolicy models, AssistantChannelTurnBuilder builder,
    IAssistantChannelLedgerService ledger, IAssistantChannelProvider provider, IAssistantSettingsService settings,
    TimeProvider clock, IOptions<AssistantOptions> options, ITimeZoneService zones, IConversationPreparation? preparation = null)
{
    internal async Task<Result<ConversationProposal>> ExecuteAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantRequestPlace place, ConversationAgentConfig agent, bool manual, CancellationToken ct)
    {
        var localDate = AssistantChannelTurnBuilder.LocalDate(turn, place, zones);
        var recoveryKey = AssistantChannelProposalPolicy.RecoveryKey(turn, agent, manual);
        var discardId = recoveryKey is null ? null : AssistantChannelProposalPolicy.DiscardId(turn, manual);
        if (recoveryKey is not null && await ReplayAsync(turn, binding, agent, recoveryKey, discardId, localDate, ct) is { } replay) return replay;

        var configured = await models.ResolveAsync(ct);
        if (configured.IsFailure)
            return configured.Error.Code == ConversationAgentErrors.UnavailableCode ? configured.Error : ConversationAgentErrors.ProviderFailed;
        var model = configured.Value;
        var messages = await builder.BuildAsync(turn, agent, place, clock.GetUtcNow().UtcDateTime, ct);
        if (!provider.Fits(model.Binding, messages)) return ConversationAgentErrors.ProviderFailed;
        var opened = await provider.OpenAsync(model.Binding, ct);
        if (opened.IsFailure)
        {
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, opened.Error.Code, model.Version, ct);
            return ConversationAgentErrors.ProviderFailed;
        }
        using var client = opened.Value;

        var admitted = await AdmitAsync(turn, binding, model, place, ct);
        if (admitted.IsFailure) return ChannelError(admitted.Error);
        var previous = admitted.Value;
        // Otra copia pudo liquidar entre la lectura anterior y el bloqueo de admisión.
        if (previous.IsTerminal && previous.Id == turn.TurnId && recoveryKey is not null)
            return await ReplayAsync(turn, binding, agent, recoveryKey, discardId, localDate, ct) ?? ConversationAgentErrors.Uncertain;
        if (previous.IsTerminal) return previous.CallSequence > 0 ? ConversationAgentErrors.Uncertain : ConversationAgentErrors.ProviderFailed;
        if (previous.CallStarted)
            return previous.DeadlineAtUtc > clock.GetUtcNow().UtcDateTime ? ConversationAgentErrors.Retryable : ConversationAgentErrors.Uncertain;
        if (previous.ModelId != model.Binding.ModelId || previous.ProviderModelId != model.Binding.ProviderModelId
            || previous.Effort != model.Binding.Effort.ToString()
            || (previous.Funding == AssistantKeyFunding.OwnKey) != (model.Binding.Mode == AssistantMode.OwnKey))
            return ConversationAgentErrors.ProviderFailed;

        var started = await ledger.BeginAsync(turn, binding, ct);
        if (started.IsFailure) return ChannelError(started.Error);
        AssistantChannelProviderResponse response;
        try
        {
            var pending = provider.InvokeAsync(client, messages, ct);
            using var progress = await ObserveAsync(turn, binding, manual, pending, ct);
            response = await pending;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { response = new(null, null, AssistantErrors.ProviderUncertainCode); }
        var mixedOffer = false;
        var proposal = response.FailureCode is null
            ? AssistantChannelProposalPolicy.Parse(response.Text, turn, agent, out mixedOffer, place.Culture,
                AssistantChannelTurnBuilder.RequestTime(messages), localDate) : null;
        return await FinishAsync(turn, binding, model, mixedOffer ? discardId : null, response, proposal, recoveryKey);
    }

    private Task<IDisposable?> ObserveAsync(ConversationTurn turn, AssistantFinancialBinding binding, bool manual,
        Task pending, CancellationToken ct) =>
        !manual && !pending.IsCompleted && preparation is not null
            && turn.BurstDueAtUtc is { } due && binding.ScopeTenantId is { } tenantId
            && binding.ChannelId == turn.ChannelId && binding.ChannelConversationId == turn.ChannelConversationId
            ? preparation.BeginAsync(tenantId, turn.ChannelId, turn.ChannelConversationId, turn.TurnId, due, pending, ct)
            : Task.FromResult<IDisposable?>(null);

    private async Task<Result<ConversationProposal>> FinishAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, Guid? discarded, AssistantChannelProviderResponse response, ConversationProposal? proposal, string? recoveryKey)
    {
        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var finished = await ledger.FinishAsync(turn, binding, response, proposal, recoveryKey, discarded, finish.Token);
        if (finished.IsFailure) return ConversationAgentErrors.Uncertain;
        await settings.RecordProviderOutcomeAsync(model.Binding.Mode, response.FailureCode, model.Version, finish.Token);
        if (discarded is not null) return ConversationAgentErrors.NoAction;
        if (proposal is not null) return proposal;
        return response.FailureCode == AssistantErrors.ProviderUncertainCode
            ? ConversationAgentErrors.Uncertain : ConversationAgentErrors.ProviderFailed;
    }

    private async Task<Result<ConversationProposal>?> ReplayAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        ConversationAgentConfig agent, string recoveryKey, Guid? discardId, DateOnly? localDate, CancellationToken ct)
    {
        var replay = await ledger.ReplayProposalAsync(turn, binding, recoveryKey, discardId, ct);
        if (replay.IsFailure) return replay.Error;
        if (replay.Value is not { } stored) return null;
        var recovered = AssistantChannelProposalPolicy.Restore(stored, turn, agent, out var noAction, localDate);
        if (recovered is not null) return recovered;
        return noAction ? ConversationAgentErrors.NoAction : ConversationAgentErrors.Uncertain;
    }

    private static Error ChannelError(Error error) => error.Code switch
    {
        AssistantErrors.LimitMonthlyReachedCode => ConversationAgentErrors.MonthlyLimitReached,
        _ when error.Code == AssistantErrors.TurnInProgress.Code => ConversationAgentErrors.Retryable,
        _ => ConversationAgentErrors.ProviderFailed,
    };

    private async Task<Result<AssistantTurnWork>> AdmitAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct)
    {
        var result = await ledger.AdmitAsync(turn, binding, model, place, ct);
        return result.IsSuccess && result.Value.Id != turn.TurnId
            ? await ledger.AdmitAsync(turn, binding, model, place, ct)
            : result;
    }
}
