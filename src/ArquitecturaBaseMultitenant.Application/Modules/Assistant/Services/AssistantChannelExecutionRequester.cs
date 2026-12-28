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
    TimeProvider clock, IOptions<AssistantOptions> options)
{
    internal async Task<Result<ConversationProposal>> ExecuteAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantRequestPlace place, ConversationAgentConfig agent, bool manual, CancellationToken ct)
    {
        var recoveryKey = AssistantChannelProposalPolicy.RecoveryKey(turn, agent, manual);
        if (recoveryKey is not null && await ReplayAsync(turn, binding, agent, recoveryKey, ct) is { } replay) return replay;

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
            return await ReplayAsync(turn, binding, agent, recoveryKey, ct) ?? ConversationAgentErrors.Uncertain;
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
        try { response = await provider.InvokeAsync(client, messages, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { response = new(null, null, AssistantErrors.ProviderUncertainCode); }
        return await FinishAsync(turn, binding, model, agent, manual, response, recoveryKey);
    }

    private async Task<Result<ConversationProposal>> FinishAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, ConversationAgentConfig agent, bool manual, AssistantChannelProviderResponse response, string? recoveryKey)
    {
        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var mixedOffer = false;
        var proposal = response.FailureCode is null
            ? AssistantChannelProposalPolicy.Parse(response.Text, turn, agent, out mixedOffer) : null;
        // En una ráfaga automática el único recibo recuperable de la mezcla es no hacer nada.
        if (mixedOffer && !manual && turn.BurstDueAtUtc is not null) proposal = AssistantChannelProposalPolicy.Ignore;
        var finished = await ledger.FinishAsync(turn, binding, response, proposal, recoveryKey, finish.Token);
        if (finished.IsFailure) return ConversationAgentErrors.Uncertain;
        await settings.RecordProviderOutcomeAsync(model.Binding.Mode, response.FailureCode, model.Version, finish.Token);
        if (proposal is not null)
            return mixedOffer && !turn.AllowedActions.Any(action => action.Kind == ConversationActionKind.Ignore)
                ? ConversationAgentErrors.NoAction : proposal;
        return response.FailureCode == AssistantErrors.ProviderUncertainCode
            ? ConversationAgentErrors.Uncertain : ConversationAgentErrors.ProviderFailed;
    }

    private async Task<Result<ConversationProposal>?> ReplayAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        ConversationAgentConfig agent, string recoveryKey, CancellationToken ct)
    {
        var replay = await ledger.ReplayProposalAsync(turn, binding, recoveryKey, ct);
        if (replay.IsFailure) return replay.Error;
        if (replay.Value is not { } stored) return null;
        var recovered = AssistantChannelProposalPolicy.Restore(stored, turn, agent, out var noAction);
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
