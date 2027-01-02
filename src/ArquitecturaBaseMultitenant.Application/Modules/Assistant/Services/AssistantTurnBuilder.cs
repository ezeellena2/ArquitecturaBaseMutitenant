using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantTurnBuilder(IAssistantTurnRepository turns, IAssistantDurableRepository durable,
    AssistantConversationPolicy policy, ICurrentUser user, AssistantSnapshotPrivacyGuard privacy, AssistantProposalHistoryBuilder proposals,
    IAssistantReportRepository reports, TimeProvider clock, AssistantHomeAuthoringPolicy homeAuthoring)
{
    private Guid Owner => user.UserId ?? throw new InvalidOperationException("A session is required.");
    private Domain.Users.Access Access => user.Access ?? throw new InvalidOperationException("An access is required.");

    internal async Task<Result<AssistantTurnRead>> ReadAsync(Guid id, int after, CancellationToken ct)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var turn = await turns.ReadStreamAsync(Owner, Access, id, ct);
        if (turn is null) return AssistantErrors.TurnNotFound;
        if (turn.Binding is not { } binding) return AssistantErrors.ConversationNotFound;
        var frames = new List<AssistantTurnFrame>();
        if (after < 0) frames.Add(AssistantTurnJson.Frame("start", 0,
            new AssistantStartEventResponse(id, turn.UserMessageId, turn.AssistantMessageId, turn.AdmissionVersion ?? binding.Version)));
        frames.AddRange(AssistantTurnJson.Restore<List<AssistantTurnFrame>>(turn.EventsJson).Where(frame => frame.Sequence > after));
        if (frames.Any(frame => frame.Event == "title"))
        {
            var conversation = await turns.ReadTitleAsync(Owner, Access, turn.ConversationId, ct);
            if (conversation is null) return AssistantErrors.ConversationNotFound;
            if (conversation.IsTitleManual) frames.RemoveAll(frame => frame.Event == "title");
            for (var index = 0; index < frames.Count; index++)
                if (frames[index].Event == "title")
                {
                    var title = frames[index].Data.Deserialize<AssistantTitleEventResponse>(AssistantTurnJson.Options)!;
                    frames[index] = AssistantTurnJson.Frame("title", frames[index].Sequence, title with { Version = conversation.Version });
                }
        }
        var terminal = turn.Status is AssistantTurnStatus.Complete or AssistantTurnStatus.Stopped or AssistantTurnStatus.Failed;
        if (terminal && turn.Sequence + 1 > after)
        {
            if (binding.SnapshotJson is null) return AssistantErrors.ConversationNotFound;
            var snapshot = await PresentAuthoringAsync(id, turn.Status, Restore(binding.SnapshotJson, binding.Version), ct);
            frames.Add(snapshot.ErrorCode is { } code
                ? AssistantTurnJson.Frame("error", turn.Sequence + 1, new AssistantErrorEventResponse(id, code, id.ToString("N"), null, AssistantFailedStatus.Failed))
                : AssistantTurnJson.Frame("done", turn.Sequence + 1, snapshot.Result));
        }
        var safe = await privacy.CheckAsync(Owner, binding.SubjectUserIds, ct);
        if (safe.IsFailure) return safe.Error;
        if (!await turns.TurnExistsAsync(Owner, Access, id, ct)) return AssistantErrors.TurnNotFound;
        // El permiso o la copia pueden vencer durante la lectura. Descartamos también los eventos parciales.
        allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (binding.CreatedAtUtc <= AssistantSnapshotRetentionIndex.ContentCutoffUtc(clock.GetUtcNow().UtcDateTime))
            return AssistantErrors.ConversationNotFound;
        return new AssistantTurnRead(frames, terminal);
    }
    internal async Task<Result<IdempotentReplayResponse>> ReplayAsync(IdempotentReference reference, CancellationToken ct)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var binding = await durable.GetByIdAsync(Owner, Access, reference.Id, ct);
        if (binding is null || binding.Reference != reference || !AssistantSnapshotRetentionPolicy.HasContent(binding, clock.GetUtcNow().UtcDateTime)) return AssistantErrors.ConversationNotFound;
        Guid turnId;
        try { turnId = AssistantTurnJson.Restore<Guid>(binding.SnapshotJson!); }
        catch (System.Text.Json.JsonException) { turnId = Restore(binding.SnapshotJson!, binding.Version).Result.TurnId; }
        var turn = await turns.GetAsync(Owner, Access, turnId, false, ct);
        if (turn is null) return AssistantErrors.ConversationNotFound;
        if (turn.Status is AssistantTurnStatus.Pending or AssistantTurnStatus.Running) return AssistantErrors.TurnInProgress;
        allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var safe = await privacy.CheckAsync(Owner, binding.SubjectUserIds, ct);
        if (safe.IsFailure) return safe.Error;
        binding = await durable.GetByIdAsync(Owner, Access, reference.Id, ct);
        if (binding is null || !AssistantSnapshotRetentionPolicy.HasContent(binding, clock.GetUtcNow().UtcDateTime)
            || await turns.GetAsync(Owner, Access, turnId, false, ct) is not { } current) return AssistantErrors.ConversationNotFound;
        var snapshot = await PresentAuthoringAsync(current.Id, current.Status, Restore(binding.SnapshotJson!, binding.Version), ct);
        return new IdempotentReplayResponse<AssistantTurnResultResponse>(reference, snapshot.Result);
    }

    private async Task<AssistantTurnSnapshot> PresentAuthoringAsync(Guid id, AssistantTurnStatus status, AssistantTurnSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot.ErrorCode is not null || snapshot.Result.Message.Proposal?.AuthoringCheck() is not { } proposal) return snapshot;
        var current = await proposals.CurrentAsync(Owner, Access, proposal.ProposalId, ct);
        if (current is { State: AssistantProposalState.New } && status == AssistantTurnStatus.Complete)
            current = current with { TurnId = id };
        return snapshot with { Result = snapshot.Result with { Message = snapshot.Result.Message with { Proposal = current } } };
    }
    /// <summary>Lo que selló el turno para las herramientas de acciones (0068 §6), con su modelo; null si no ofrece ninguna.</summary>
    internal async Task<Actions.AssistantActionTurn?> ActionsAsync(Guid id, CancellationToken ct)
    {
        if (await turns.GetAsync(Owner, Access, id, false, ct) is not AssistantTurn { OfferedActions: not null } turn) return null;
        var work = await turns.GetWorkAsync(id, false, ct);
        // Una por turno (0068 §8): la que ya quedó guardada con el mensaje del asistente.
        return work is null ? null : new(AssistantAuthoringTools.WithoutAuthoring(turn.ReadOfferedActions()), work.ProviderModelId,
            await proposals.ExistsForMessageAsync(turn.ConversationId, turn.AssistantMessageId, ct));
    }

    internal async Task<AssistantSealedAuthoringTurn?> AuthoringAsync(Guid id, CancellationToken ct)
    {
        if (await turns.GetAsync(Owner, Access, id, false, ct) is not AssistantTurn { OfferedActions: not null } turn) return null;
        var work = await turns.GetWorkAsync(id, false, ct);
        if (work is null) return null;
        var keys = await homeAuthoring.ReadToolsAsync(turn, work, ct);
        if (keys.Count == 0) return null;
        var request = (await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.UserMessageId])).SingleOrDefault();
        if (request is not { Role: AssistantMessageRole.User }) return null;
        if (await proposals.ExistsForMessageAsync(turn.ConversationId, turn.AssistantMessageId, ct))
            return new(turn.ConversationId, request, keys, AlreadyProposed: true);
        var prior = await homeAuthoring.ReadSpreadsheetSourceAsync(turn, work, ct);
        return prior.IsFailure ? null : new(turn.ConversationId, request, keys, AlreadyProposed: false, ContinuedSpreadsheet: prior.Value);
    }

    internal async Task<Result<AssistantContinuedSpreadsheet?>> AuthoringSpreadsheetAsync(Guid id, CancellationToken ct)
    {
        if (await turns.GetAsync(Owner, Access, id, false, ct) is not AssistantTurn turn
            || await turns.GetWorkAsync(id, false, ct) is not { } work)
            return AssistantErrors.TurnNotFound;
        return await homeAuthoring.ReadSpreadsheetSourceAsync(turn, work, ct);
    }

    /// <summary>Si el mensaje del turno ya tiene su reporte (ADR 0074, pilar 2): uno por turno. Plataforma no tiene reportes.</summary>
    internal async Task<bool> ReportedAsync(Guid id, CancellationToken ct) =>
        await turns.GetAsync(Owner, Access, id, false, ct) is AssistantTurn turn
            && await reports.ExistsForMessageAsync(turn.ConversationId, turn.AssistantMessageId, ct);

    /// <summary>
    /// Lo que la historia del turno lleva de cada propuesta de la conversación (0068 §7): la acción y lo que escribió el modelo,
    /// por mensaje; nunca lo resuelto ni los nombres.
    /// </summary>
    internal Task<IReadOnlyDictionary<Guid, string>> ProposalHistoryAsync(Guid conversationId, IReadOnlyList<Guid> messageIds, CancellationToken ct) =>
        proposals.HistoryAsync(Owner, Access, conversationId, messageIds, ct);

    internal async Task<Result<bool>> CheckAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var turn = await turns.GetAsync(Owner, Access, id, false, ct);
        if (turn is null) return AssistantErrors.TurnNotFound;
        var bound = await durable.GetByIdAsync(Owner, Access, turn.BindingId, ct);
        if (bound?.SnapshotJson is null) return AssistantErrors.ConversationNotFound;
        var protectedSubjects = await privacy.CheckAsync(Owner, bound.SubjectUserIds, ct);
        if (protectedSubjects.IsFailure) return protectedSubjects.Error;
        var work = await turns.GetWorkAsync(id, false, ct);
        if (work is not null && !await policy.IsChannelCurrentAsync(work, ct)) return AssistantErrors.TurnAccessRevoked;
        return work is not null && !work.IsTerminal && work.LeaseId == lease && !work.StopRequested && work.DeadlineAtUtc > clock.GetUtcNow().UtcDateTime;
    }
    private static AssistantTurnSnapshot Restore(string json, uint version)
    {
        var snapshot = AssistantTurnJson.Restore<AssistantTurnSnapshot>(json);
        return snapshot with
        {
            Result = snapshot.Result with
            {
                ConversationVersion = snapshot.Result.ConversationVersion == 0 ? version : snapshot.Result.ConversationVersion,
                Message = snapshot.Result.Message with { Version = version },
            }
        };
    }
}

internal sealed record AssistantSealedAuthoringTurn(Guid ConversationId, AssistantMessageResponse Request,
    IReadOnlySet<string> Keys, bool AlreadyProposed, AssistantContinuedSpreadsheet? ContinuedSpreadsheet = null);
