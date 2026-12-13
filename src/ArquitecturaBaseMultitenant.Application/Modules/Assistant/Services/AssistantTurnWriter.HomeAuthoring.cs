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
        // KAN-709: sin guardia propia. La del claim despierta antes de este vencimiento, ve el lease vivo y se reagenda sola.
        return await signals.RenewAsync(work, nowUtc, ct) ? Result.Success() : AssistantErrors.TurnInProgress;
    }
}
