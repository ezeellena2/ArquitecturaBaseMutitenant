using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result> StartHomeAuthoringAsync(Guid id, Guid lease, int sequence, AssistantHomeAuthoringKind kind, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (homeAuthoring is null || turn is not AssistantTurn local
            || work.EngineVersion != AssistantTurnWork.HomeAuthoringHandoffEngineVersion
            || work.AuthoringHandoffKind is not null || work.StopRequested || work.CallStarted || work.CallSequence != sequence)
            return AssistantErrors.TurnInProgress;
        var selected = await homeAuthoring.ChooseAsync(local, work, kind, ct);
        if (selected.IsFailure) return selected.Error;

        var configuration = selected.Value.Configuration;
        var price = AssistantPriceSnapshotBuilder.Build(configuration.Model, configuration.Reference);
        var reserved = await usage.ReserveAuthoringRemainderAsync(Binding, id, sequence, price, configuration.MonthlyBudget, ct);
        if (reserved.IsFailure) return reserved.Error;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!work.TrySealAuthoringHandoff(selected.Value.Handoff, lease, sequence, nowUtc))
            return AssistantErrors.TurnInProgress;
        work.Renew(nowUtc, signals.LeaseDuration);
        // Se confirma junto al lease del pase. El guardia de la llamada anterior puede despertar antes de este vencimiento.
        await signals.ScheduleGuardAsync(id, ct);
        return Result.Success();
    }
}
