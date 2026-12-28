using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Comprueba el acceso al guardar avances del turno y vincula los datos consultados a la respuesta.</summary>
internal sealed partial class AssistantTurnWriter
{
    internal async Task<Result> HeartbeatAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (_, work) = loaded.Value;
        if (work.StopRequested || work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime) return AssistantErrors.TurnInProgress;
        // KAN-708: un lease vencido que perdió su lugar no se renueva; el latido falla y el turno vuelve a la fila.
        return await signals.RenewAsync(work, clock.GetUtcNow().UtcDateTime, ct) ? Result.Success() : AssistantErrors.TurnInProgress;
    }
    internal async Task<Result> CheckpointAsync(Guid id, Guid lease, string? delta, AssistantCallUsage? counts, bool ended, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct, usesConsulted: !string.IsNullOrEmpty(delta));
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (work.StopRequested) return AssistantErrors.TurnInProgress;
        if (counts is not null)
        {
            var recorded = await usage.RecordUsageAsync(Binding, id, work.CallSequence, counts, ct, AssistantAuthoringTools.WasOffered(turn));
            if (recorded.IsFailure) return recorded;
        }
        if (!string.IsNullOrEmpty(delta))
        {
            await turns.CheckpointMessageAsync(Owner, Access, turn, delta, null, ct);
            Append(turn, "delta", new AssistantDeltaEventResponse(id, turn.Sequence + 1, delta));
        }
        if (ended) work.EndCall();
        // Lo que ya respondió el proveedor se guarda igual; sin lugar, el lease no se renueva y el próximo latido falla.
        await signals.RenewAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        return Result.Success();
    }
    internal async Task<Result> ToolStateAsync(Guid id, Guid lease, string key, string labelKey, string? label, AssistantToolState state, CancellationToken ct)
    {
        var loaded = await LoadAsync(id, lease, true, ct);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (work.StopRequested) return AssistantErrors.TurnInProgress;
        Append(turn, "tool", new AssistantToolEventResponse(id, key, state, labelKey, label));
        await signals.RenewAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        return Result.Success();
    }
    /// <summary>Ata los sujetos de una herramienta al turno y a su mensaje; <paramref name="also"/> escribe con ellos, como la propuesta.</summary>
    internal async Task<Result> BindSubjectsAsync(Guid id, Guid lease, IReadOnlyList<Guid> subjects,
        IReadOnlyList<AssistantSubjectLabel> subjectLabels, Func<IAssistantTurn, CancellationToken, Task<Result>>? also, CancellationToken ct,
        IReadOnlyList<Guid>? memberSubjects = null, AssistantStoredSource? source = null, string? queryKey = null,
        IReadOnlyList<AssistantMessageChoiceResponse>? choices = null, System.Text.Json.JsonElement? choiceArguments = null)
    {
        var loaded = await LoadAsync(id, lease, true, ct, subjects, usesConsulted: true);
        if (loaded.IsFailure) return loaded.Error;
        var (turn, work) = loaded.Value;
        if (work.StopRequested) return AssistantErrors.TurnInProgress;
        if (memberSubjects is { Count: > 0 })
        {
            var membersSafe = await policy.CheckMemberSubjectsAsync(Access, memberSubjects, ct);
            if (membersSafe.IsFailure) return membersSafe.Error;
        }
        await turns.AddSubjectsAsync(Owner, Access, turn.BindingId, subjects, subjectLabels, ct,
            memberSubjects, source, queryKey, choices, choiceArguments);
        return also is null ? Result.Success() : await also(turn, ct);
    }
}
