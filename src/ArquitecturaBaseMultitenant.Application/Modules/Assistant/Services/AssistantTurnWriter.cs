using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Escribe el avance de un turno del asistente dentro de la transacción de <see cref="AssistantTurnService"/>: el claim
/// (<c>.Claim</c>), las llamadas al proveedor (<c>.Calls</c>), el avance mientras corre (<c>.Progress</c>) y el cierre
/// (<c>.Completion</c>). Cada paso relee el turno con sus locks en <c>LoadAsync</c> (KAN-66).
/// </summary>
internal sealed partial class AssistantTurnWriter(IAssistantTurnRepository turns, IAssistantDurableRepository durable,
    AssistantConversationPolicy policy, AssistantUsageWriter usage, AssistantExecutionIdentityResolver identity,
    AssistantSnapshotPrivacyGuard privacy, AssistantTurnSignalIssuer signals, TimeProvider clock, AssistantHomeAuthoringPolicy? homeAuthoring = null)
{
    private Guid Owner => identity.Owner;
    private Domain.Users.Access Access => identity.Access;
    private AssistantFinancialBinding Binding => new(Owner, Access, identity.TenantId);

    // Lo que consultó la respuesta en curso: cada guardado de texto, cada llamada nueva al modelo y el cierre vuelven a mirar que quien
    // pregunta lo siga pudiendo ver. Vive con el alcance del turno: uno retomado después de una caída no tiene texto nuevo que guardar.
    private readonly List<AssistantReadRequirement> _consulted = [];
    internal bool NeedsScreen { get; private set; }

    internal void Remember(AssistantReadRequirement? consulted)
    {
        if (consulted is null) return;
        _consulted.Add(consulted);
        NeedsScreen |= consulted.ExternalText;
    }

    private async Task<Result<(IAssistantTurn Turn, AssistantTurnWork Work)>> LoadAsync(Guid id, Guid? lease, bool authorize, CancellationToken ct,
        IReadOnlyList<Guid>? additionalSubjects = null, bool usesConsulted = false)
    {
        var hint = await turns.GetAsync(Owner, Access, id, false, ct);
        if (hint is null) return AssistantErrors.TurnNotFound;
        var original = await durable.GetByIdAsync(Owner, Access, hint.BindingId, ct);
        if (original?.SnapshotJson is null) return AssistantErrors.ConversationNotFound;
        var fencedSubjects = original.SubjectUserIds.Concat(additionalSubjects ?? []).Distinct().Order().ToArray();
        var ownerSafe = await privacy.LockAsync(Owner, fencedSubjects, ct);
        if (ownerSafe.IsFailure) return ownerSafe.Error;
        await durable.LockAsync(Owner, Access, Guid.Empty, hint.ConversationId, ct);
        var work = await turns.GetWorkAsync(id, true, ct);
        if (work is null || work.OwnerUserId != Owner || work.Access != Access || work.ScopeTenantId != identity.TenantId) return AssistantErrors.TurnNotFound;
        if (work.IsTerminal || lease is not null && work.LeaseId != lease) return AssistantErrors.TurnInProgress;
        var turn = await turns.GetAsync(Owner, Access, id, true, ct);
        if (turn is null) return AssistantErrors.TurnNotFound;
        var bound = await durable.GetByIdAsync(Owner, Access, turn.BindingId, ct);
        if (bound?.SnapshotJson is null) return AssistantErrors.ConversationNotFound;
        if (bound.SubjectUserIds.Except(fencedSubjects).Any()) return AssistantErrors.TurnInProgress;
        var safeSubjects = await privacy.CheckAsync(Owner, fencedSubjects, ct);
        if (safeSubjects.IsFailure) return safeSubjects.Error;
        if (authorize)
        {
            var allowed = await policy.AuthorizeAsync(usesConsulted ? _consulted : [], ct);
            if (allowed.IsFailure) return allowed.Error;
            if (!await policy.IsChannelCurrentAsync(work, ct)) return AssistantErrors.TurnAccessRevoked;
        }
        return (turn, work);
    }

    private static void Append(IAssistantTurn turn, string kind, object data)
    {
        var events = AssistantTurnJson.Restore<List<AssistantTurnFrame>>(turn.EventsJson);
        events.Add(AssistantTurnJson.Frame(kind, turn.Sequence + 1, data));
        turn.Checkpoint(AssistantTurnJson.Serialize(events), turn.Sequence + 1);
    }
}
internal sealed record AssistantTurnSnapshot(AssistantTurnResultResponse Result, string? ErrorCode);
