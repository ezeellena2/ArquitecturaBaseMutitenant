using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantChannelWorkWriter(IAssistantChannelWorkRepository channels, IAssistantTurnRepository turns,
    AssistantLimitGuard limits, AssistantUsageWriter usage, AssistantChannelWorkFinalizer finalizer, AssistantTurnSignalIssuer signals, IOptions<AssistantOptions> options, TimeProvider clock)
{
    internal async Task<Result<AssistantTurnWork>> AdmitAsync(ConversationTurn turn, AssistantFinancialBinding binding,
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
            if (!Matches(previous, binding)) return AssistantErrors.TurnNotFound;
            return previous;
        }

        var admitted = await limits.ReserveAsync(new AssistantFinanceAdmission(turn.TurnId, binding, model.Binding.Mode, 0,
            model.Budget, place.TimeZoneId, model.Price, null), ct);
        if (admitted.IsFailure) return admitted.Error;
        var work = AssistantTurnWork.CreateChannel(turn.TurnId, binding, place.Culture, place.TimeZoneId, model.Binding.ModelId,
            model.Binding.ProviderModelId, model.Binding.Effort.ToString(), admitted.Value.Funding, now, now.Add(options.Value.TurnTimeout));
        var trace = turn.TraceParent ?? (Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.Id : null);
        if (trace is { Length: AssistantTurnWork.TraceParentLength } && ActivityContext.TryParse(trace, null, out _))
            work.RecordTrace(trace);
        turns.Add(work);
        await signals.ScheduleChannelExpiryAsync(work.Id, ct);
        return work;
    }

    internal async Task<Result> BeginAsync(ConversationTurn turn, AssistantFinancialBinding binding, CancellationToken ct)
    {
        await channels.LockAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        var work = await turns.GetWorkAsync(turn.TurnId, true, ct);
        if (work is null || !Matches(work, binding)) return AssistantErrors.TurnNotFound;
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

    internal async Task<Result> FinishAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, bool validProposal, CancellationToken ct)
    {
        await channels.LockAsync(turn.ChannelId, turn.ChannelConversationId, ct);
        var work = await turns.GetWorkAsync(turn.TurnId, true, ct);
        if (work is null || !Matches(work, binding)) return AssistantErrors.TurnNotFound;
        return await finalizer.FinishAsync(work, binding, response, validProposal, ct);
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
        && work.ChannelConversationId == binding.ChannelConversationId && work.EngineVersion == AssistantTurnWork.CurrentEngineVersion;
}
