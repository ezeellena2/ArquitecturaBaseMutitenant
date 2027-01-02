using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantTurnWriter
{
    private async Task<Result> FailWithoutContentAsync(IAssistantTurn turn, AssistantTurnWork work, CancellationToken ct)
    {
        turn.Finish("Failed"); work.Finish("Failed");
        await turns.FinishMessageStatusAsync(Owner, Access, turn, "Failed", ct);
        await turns.SetSnapshotAsync(Owner, Access, turn.BindingId, null, ct);
        return Result.Success();
    }

    internal async Task<Result> CompleteAsync(Guid id, Guid lease, string status, string? code, CancellationToken ct)
    {
        // Final accounting does not depend on live permission/feature/notice. It uses the admitted binding.
        var hint = await turns.GetAsync(Owner, Access, id, false, ct);
        var mayWriteContent = false;
        if (hint is not null)
        {
            var original = await durable.GetByIdAsync(Owner, Access, hint.BindingId, ct);
            var fenced = await privacy.LockAsync(Owner, original?.SubjectUserIds ?? [], ct);
            mayWriteContent = fenced.IsSuccess;
            await durable.LockAsync(Owner, Access, Guid.Empty, hint.ConversationId, ct);
        }
        var work = await turns.GetWorkAsync(id, true, ct);
        if (work is null || work.OwnerUserId != Owner || work.Access != Access || work.ScopeTenantId != identity.TenantId) return AssistantErrors.TurnNotFound;
        if (work.IsTerminal) return Result.Success();
        if (work.LeaseId != lease) return AssistantErrors.TurnInProgress;
        if (work.StopRequested) status = "Stopped";
        // Al vencer el plazo, lo que el worker supo del proveedor se conserva (0064 §7): un paso cortado en vuelo es incierto, no
        // «no disponible», y una respuesta del proveedor dice su motivo. Lo demás queda como no disponible.
        else if (work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime)
        {
            status = "Failed";
            code = code is not null && AssistantErrors.ProviderFailureCodes.Contains(code) ? code : AssistantErrors.ProviderUnavailable.Code;
        }
        // 0064 §7: lo que arregla el operador no se le dice a quien paga con la clave de la plataforma.
        code = AssistantProviderIssuePolicy.Shown(code, work.Funding, work.Access);
        var completed = await usage.CompleteAsync(Binding, id, ct);
        if (completed.IsFailure) return completed;
        work.Finish(status);
        await signals.AnnounceAnswerAsync(work, ct);
        signals.StageNotice(Owner, id);
        // KAN-708: el lugar que deja lo toma la que espera.
        await signals.WakeAfterFinishAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        // Deletion can race a provider callback; no deleted content is reconstructed.
        if (!mayWriteContent) return Result.Success();
        return await WriteCompletionSnapshotAsync(id, work, status, code, ct);
    }

    private async Task<Result> WriteCompletionSnapshotAsync(Guid id, AssistantTurnWork work, string status, string? code, CancellationToken ct)
    {
        var safe = await privacy.CheckAsync(Owner, [], ct);
        if (safe.IsFailure) return Result.Success();
        var turn = await turns.GetAsync(Owner, Access, id, true, ct);
        if (turn is null) return Result.Success();
        // La que ya falló no entrega nada nuevo. Las demás se cierran con su motivo si a quien pregunta le quitaron algo de lo
        // consultado: lo guardado estaba autorizado cuando se guardó, así que queda, y la conversación sigue.
        var allowed = await policy.AuthorizeAsync(status == "Failed" ? [] : _consulted, ct);
        if (allowed.IsFailure && allowed.Error.Code == AssistantErrors.TurnAccessRevokedCode)
        {
            (status, code) = ("Failed", allowed.Error.Code);
            work.Finish(status);
        }
        // Only technical terminal metadata changes after revocation; do not read partial chat for a new snapshot.
        else if (allowed.IsFailure) return await FailWithoutContentAsync(turn, work, ct);
        var binding = await durable.GetByIdAsync(Owner, Access, turn.BindingId, ct);
        if (binding?.SnapshotJson is null) return Result.Success();
        var safeSubjects = await privacy.CheckAsync(Owner, binding.SubjectUserIds, ct);
        if (safeSubjects.IsFailure) return await FailWithoutContentAsync(turn, work, ct);
        var historyMembers = (await turns.ListHistoryPrivacyAsync(Owner, Access, turn.ConversationId, ct))
            .SelectMany(row => row.SubjectMemberIds ?? []).Distinct().ToArray();
        if (historyMembers.Length > 0 && (await policy.CheckMemberSubjectsAsync(Access, historyMembers, ct)).IsFailure)
            return await FailWithoutContentAsync(turn, work, ct);
        await turns.CheckpointMessageAsync(Owner, Access, turn, null, status, ct);
        turn.Finish(status);
        if (work.Channel is not null && status == "Complete" && turn is AssistantTurn person)
            person.SealChannelReads(AssistantChannelReadsBuilder.Write(_consulted));
        var culture = System.Globalization.CultureInfo.GetCultureInfo(work.Culture);
        var messages = await turns.ListMessagesAsync(Owner, Access, turn.ConversationId, ct, [turn.AssistantMessageId], culture);
        var message = messages.Single(row => row.Id == turn.AssistantMessageId) with { Status = Enum.Parse<AssistantMessageStatus>(status), Version = 0 };
        message = await policy.ProjectReplySourcesAsync(Access, message, culture, ct);
        var counted = await usage.ReadTurnUsageAsync(Binding, id, ct);
        var result = new AssistantTurnResultResponse(id, message, 0, counted);
        var conversation = await turns.GetConversationAsync(Owner, Access, turn.ConversationId, null, ct);
        if (conversation is null) return Result.Success();
        turns.TouchActivity(conversation, clock.GetUtcNow().UtcDateTime);
        // Completar sólo escribe la actividad técnica. La versión editable se
        // conserva en el snapshot; xmin del binding pertenece a otra fila.
        result = result with { ConversationVersion = conversation.Version };
        await turns.SetSnapshotAsync(Owner, Access, turn.BindingId, AssistantTurnJson.Serialize(new AssistantTurnSnapshot(result, status == "Failed" ? code ?? AssistantErrors.ProviderUnavailable.Code : null)), ct);
        return Result.Success();
    }
    internal async Task<Result> RecoverAsync(Guid id, Guid lease, CancellationToken ct)
    {
        var work = await turns.GetWorkAsync(id, true, ct);
        if (work is null || work.OwnerUserId is not { } owner || work.ScopeTenantId != identity.TenantId)
            return AssistantErrors.TurnNotFound;
        if (work.IsTerminal) return Result.Success();
        if (work.LeaseId != lease && work.LeaseExpiresAtUtc > clock.GetUtcNow().UtcDateTime) return AssistantErrors.TurnInProgress;
        var binding = new AssistantFinancialBinding(owner, work.Access, work.ScopeTenantId);
        var completed = await usage.CompleteAsync(binding, id, ct);
        if (completed.IsFailure) return completed;
        work.Finish("Failed");
        await signals.AnnounceAnswerAsync(work, ct);
        signals.StageNotice(owner, id);
        await signals.WakeAfterFinishAsync(work, clock.GetUtcNow().UtcDateTime, ct);
        var turn = await turns.GetAsync(owner, work.Access, id, true, ct);
        if (turn is not null)
        {
            turn.Finish("Failed");
            await turns.FinishMessageStatusAsync(owner, work.Access, turn, "Failed", ct);
            await turns.SetSnapshotAsync(owner, work.Access, turn.BindingId, null, ct);
        }
        return Result.Success();
    }
}
