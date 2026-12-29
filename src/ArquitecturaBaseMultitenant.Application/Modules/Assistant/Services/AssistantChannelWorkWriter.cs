using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Protege el trabajo de cada conversación y conserva únicamente resultados ya liquidados.</summary>
internal sealed class AssistantChannelWorkWriter(IAssistantChannelWorkRepository channels, IAssistantTurnRepository turns,
    AssistantLimitGuard limits, AssistantUsageWriter usage, AssistantChannelWorkFinalizer finalizer, AssistantTurnSignalIssuer signals, IOptions<AssistantOptions> options, TimeProvider clock,
    IAssistantDocumentWorkResultRepository documentResults)
{
    private const string DiscardPurpose = "channel-discard-v1";

    internal async Task<Result<AssistantTurnWork>> AdmitAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct)
    {
        await channels.LockAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var active = await channels.FindActiveAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        if (active is not null && active.DeadlineAtUtc <= now)
        {
            var recovered = await usage.CompleteAsync(binding, active.Id, ct);
            if (recovered.IsFailure) return recovered.Error;
            active.Finish("Failed");
            // Confirmar la liberación por separado: una negativa del nuevo turno nunca deshace este cierre.
            return active;
        }
        if (active is not null && active.Id != turn.TurnId) return AssistantErrors.TurnInProgress;

        var previous = active ?? await turns.GetWorkAsync(turn.TurnId, true, ct);
        if (previous is not null)
        {
            if (!Matches(previous, binding) || previous.OffersChannelAuthoring() != model.OffersAuthoring)
                return AssistantErrors.TurnNotFound;
            return previous;
        }

        var admitted = await limits.ReserveAsync(new AssistantFinanceAdmission(turn.TurnId, binding, model.Binding.Mode, 0,
            model.Budget, place.TimeZoneId, model.Price, null, model.OffersAuthoring), ct);
        if (admitted.IsFailure) return admitted.Error;
        var timeout = await signals.TurnTimeoutAsync(ct);
        var work = AssistantTurnWork.CreateChannel(turn.TurnId, binding, place.Culture, place.TimeZoneId, model.Binding.ModelId,
            model.Binding.ProviderModelId, model.Binding.Effort.ToString(), admitted.Value.Funding, now, now.Add(timeout),
            model.OffersAuthoring);
        var trace = turn.TraceParent ?? (Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.Id : null);
        if (trace is { Length: AssistantTurnWork.TraceParentLength } && ActivityContext.TryParse(trace, null, out _))
            work.RecordTrace(trace);
        turns.Add(work);
        await signals.ScheduleChannelExpiryAsync(work.Id, ct);
        return work;
    }

    internal async Task<Result> BeginAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct)
    {
        await channels.LockAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        var work = await turns.GetWorkAsync(turn.TurnId, true, ct);
        if (work is null || !Matches(work, binding) || work.OffersChannelAuthoring()) return AssistantErrors.TurnNotFound;
        var now = clock.GetUtcNow().UtcDateTime;
        if (work.IsTerminal || work.CallStarted || work.DeadlineAtUtc <= now
            || !work.Claim(Guid.NewGuid(), now, options.Value.LeaseDuration))
            return AssistantErrors.TurnInProgress;
        var call = await usage.BeginCallAsync(binding, turn.TurnId, 1, false, ct);
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return AssistantErrors.TurnInProgress;
        work.BeginCall(1);
        return Result.Success();
    }

    internal async Task<Result<string?>> ReplayResultAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        CancellationToken ct, string? proposalKey = null, Guid? discardId = null)
    {
        var work = await turns.GetWorkAsync(turn.TurnId, false, ct);
        if (work is null) return Result.Success<string?>(null);
        if (!Matches(work, binding) || work.OffersChannelAuthoring()) return AssistantErrors.TurnNotFound;
        var now = clock.GetUtcNow().UtcDateTime;
        if (!work.IsTerminal)
            return work.CallStarted && work.DeadlineAtUtc > now ? ConversationAgentErrors.Retryable : Result.Success<string?>(null);
        if (work.Status != AssistantTurnStatus.Complete) return ConversationAgentErrors.Uncertain;
        var stored = await documentResults.FindAsync(turn.TurnId, now, ct, proposalKey);
        // El contexto puede haber cambiado. Solo el recibo autenticado de esta ráfaga acredita el descarte.
        if (discardId is { } id && (stored is null || stored == AssistantChannelProposalPolicy.IgnoreReceipt)
            && await documentResults.FindAsync(id, now, ct, DiscardPurpose) == AssistantChannelProposalPolicy.IgnoreReceipt)
            return ConversationAgentErrors.NoAction;
        return stored is null ? ConversationAgentErrors.Uncertain : stored;
    }

    internal async Task<Result> FinishAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, bool validProposal, CancellationToken ct, string? validatedResult = null,
        string? proposalKey = null, Guid? discardId = null)
    {
        await channels.LockAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        var work = await turns.GetWorkAsync(turn.TurnId, true, ct);
        if (work is null || !Matches(work, binding) || work.OffersChannelAuthoring()) return AssistantErrors.TurnNotFound;
        var settled = await finalizer.FinishAsync(work, binding, response, validProposal, ct);
        if (settled.IsSuccess && validatedResult is not null)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            documentResults.Add(turn.TurnId, validatedResult, now, proposalKey);
            if (discardId is { } id)
                documentResults.Add(id, AssistantChannelProposalPolicy.IgnoreReceipt, now, DiscardPurpose);
        }
        return settled;
    }

    internal async Task<Result> BeginAuthoringCallAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        Guid lease, int sequence, CancellationToken ct)
    {
        var work = await LockAuthoringAsync(turn, binding, ct);
        if (work is null) return AssistantErrors.TurnNotFound;
        var now = clock.GetUtcNow().UtcDateTime;
        if (work.IsTerminal || work.StopRequested || work.CallStarted || work.DeadlineAtUtc <= now
            || sequence != work.CallSequence + 1 || sequence > AssistantTechnicalLimits.MaxCallsPerTurn)
            return AssistantErrors.TurnInProgress;
        if (sequence == 1)
        {
            if (!work.Claim(lease, now, options.Value.LeaseDuration)) return AssistantErrors.TurnInProgress;
        }
        else if (work.LeaseId != lease || work.LeaseExpiresAtUtc <= now)
        {
            return AssistantErrors.TurnInProgress;
        }
        var call = await usage.BeginCallAsync(binding, turn.TurnId, sequence, false, ct, authoring: true);
        if (call.IsFailure) return call.Error;
        if (!call.Value.IsNew) return AssistantErrors.TurnInProgress;
        work.BeginCall(sequence);
        work.Renew(now, options.Value.LeaseDuration);
        return Result.Success();
    }

    internal async Task<Result> SettleAuthoringCallAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        Guid lease, int sequence, AssistantCallUsage? counts, CancellationToken ct)
    {
        var work = await LockAuthoringAsync(turn, binding, ct);
        if (work is null) return AssistantErrors.TurnNotFound;
        if (work.IsTerminal || !work.CallStarted || work.CallSequence != sequence || work.LeaseId != lease)
            return AssistantErrors.TurnInProgress;
        if (counts is not null)
        {
            var settled = await usage.RecordUsageAsync(binding, work.Id, sequence, counts, ct, authoring: true);
            if (settled.IsFailure) return settled;
        }
        work.EndCall();
        work.Renew(clock.GetUtcNow().UtcDateTime, options.Value.LeaseDuration);
        return Result.Success();
    }

    internal async Task<Result> FinishAuthoringAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        Guid lease, bool succeeded, CancellationToken ct)
    {
        var work = await LockAuthoringAsync(turn, binding, ct);
        if (work is null) return AssistantErrors.TurnNotFound;
        var unclaimedReservation = !succeeded && work.LeaseId is null && work.CallSequence == 0;
        if (work.IsTerminal || work.LeaseId != lease && !unclaimedReservation || succeeded && work.CallStarted)
            return AssistantErrors.TurnInProgress;
        return await finalizer.FinishAsync(work, binding, new(null, null, null), succeeded, ct);
    }

    private async Task<AssistantTurnWork?> LockAuthoringAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        CancellationToken ct)
    {
        await channels.LockAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        var work = await turns.GetWorkAsync(turn.TurnId, true, ct);
        return work?.OffersChannelAuthoring() == true && Matches(work, binding) ? work : null;
    }

    internal async Task<Result> ExpireAsync(AssistantChannelExpiryRow expired, CancellationToken ct)
    {
        await channels.LockAsync(expired.ChannelId, expired.ConversationId, ct);
        var work = await turns.GetWorkAsync(expired.TurnId, true, ct);
        if (work is null || work.IsTerminal || !Matches(work, expired.Binding) || work.DeadlineAtUtc > clock.GetUtcNow().UtcDateTime)
            return Result.Success();
        return await finalizer.FinishAsync(work, expired.Binding, new(null, null, null), false, ct);
    }

    private static bool Matches(AssistantTurnWork work, AssistantFinancialBinding binding) =>
        work.OwnerUserId is null && work.ScopeTenantId == binding.ScopeTenantId && work.ChannelId == binding.ChannelId
        && work.ChannelConversationId == binding.ChannelConversationId
        && work.EngineVersion is AssistantTurnWork.ChannelEngineVersion or AssistantTurnWork.ChannelAuthoringEngineVersion;
}
