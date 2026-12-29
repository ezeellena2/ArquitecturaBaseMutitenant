using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Protege la admisión y la parada de un turno (capas-y-flujo, «Guard»): toma los locks en orden (las cuentas citadas antes
/// que la conversación), vuelve a autorizar adentro de la transacción y relee el historial preparado afuera; si cambió,
/// devuelve el error en lugar de admitir sobre un contexto viejo.
/// </summary>
internal sealed class AssistantTurnAdmissionGuard(IAssistantTurnRepository turns, IAssistantDurableRepository durable,
    AssistantSnapshotPrivacyGuard privacy, AssistantConversationPolicy policy, IAfterCommit afterCommit,
    IAssistantTurnNotifier notifier, AssistantAudioWriter audio, IAssistantAudioRepository audioRows)
{
    internal Task<Result> BindAudioAsync(ExecutionActor actor, Guid conversationId, Guid requestId, CancellationToken ct) =>
        actor.Access == Domain.Users.Access.Business ? audio.BindAsync(actor.OwnerUserId, conversationId, requestId, ct)
            : Task.FromResult(Result.Failure(AssistantAudioErrors.NotFound));

    internal void AttachAudioToMessage(Guid messageId, Guid audioRequestId) => audioRows.AttachToMessage(messageId, audioRequestId);

    internal Task<bool> HasAudioAsync(ExecutionActor actor, Guid conversationId, CancellationToken ct) =>
        actor.Access == Domain.Users.Access.Business ? audioRows.HasBoundAsync(actor.OwnerUserId, conversationId, ct) : Task.FromResult(false);

    internal void NotifyStopAfterCommit(Guid turnId) =>
        afterCommit.Add(ct => notifier.NotifyStopAsync(turnId, ct));
    /// <summary>Las cuentas citadas primero: nunca se toman después de los locks de la conversación.</summary>
    internal async Task<Result> LockAdmissionAsync(AssistantTurnPreparation prepared, Guid requestKey, Guid conversationId,
        CancellationToken ct)
    {
        var protectedOwner = await privacy.LockAsync(prepared.Actor.OwnerUserId, prepared.Subjects, ct);
        if (protectedOwner.IsFailure) return protectedOwner.Error;
        return await LockConversationAsync(prepared.Actor, requestKey, conversationId, ct);
    }

    internal async Task<Result> LockConversationAsync(ExecutionActor actor, Guid requestKey, Guid conversationId, CancellationToken ct)
    {
        await durable.LockAsync(actor.OwnerUserId, actor.Access, requestKey, conversationId, ct);
        return await policy.AuthorizeAsync(ct);
    }

    internal async Task<Result<(string? Text, string? Context)>> AdmitMessageAsync(Guid conversationId,
        SendAssistantMessageRequest input, AssistantTurnPreparation prepared, CancellationToken ct)
    {
        var actor = prepared.Actor;
        if (!await turns.ValidateAttachmentsAsync(actor.OwnerUserId, actor.Access, conversationId, input.AttachmentIds ?? [], ct))
            return AssistantErrors.AttachmentNotFound;
        if (input.AudioRequestId is { } audioId)
        {
            var audioBound = await BindAudioAsync(actor, conversationId, audioId, ct);
            if (audioBound.IsFailure) return audioBound.Error;
        }
        var safe = await RevalidateHistoryAsync(conversationId, prepared, ct);
        if (safe.IsFailure) return safe.Error;
        if (input.Choice is not { } selection) return (input.Text, prepared.ContextJson);
        if (actor.Access != Domain.Users.Access.Business || !prepared.History.Any(row => row.Id == selection.MessageId))
            return AssistantErrors.QuickQueryNotAvailable;
        var offers = await turns.ListMessagesAsync(actor.OwnerUserId, actor.Access, conversationId, ct, [selection.MessageId]);
        var offer = offers.SingleOrDefault();
        if (offer?.ChoiceOrigin is not { } origin ||
            !prepared.History.Any(row => row.Id == origin.QuestionId && row.Role == nameof(AssistantMessageRole.User)))
            return AssistantErrors.QuickQueryNotAvailable;
        var resolved = await AssistantCompanyChoicePolicy.ResolveAsync(policy, offer, selection, ct);
        if (resolved.IsFailure) return resolved.Error;
        return (resolved.Value.Label, AssistantMessageContextStorage.SerializeSelection(selection));
    }

    internal async Task<Result> RevalidateHistoryAsync(Guid conversationId, AssistantTurnPreparation prepared, CancellationToken ct)
    {
        var actor = prepared.Actor;
        var history = await turns.ListHistoryPrivacyAsync(actor.OwnerUserId, actor.Access, conversationId, ct);
        if (!AssistantTurnPreparationBuilder.IsReadable(history)) return AssistantErrors.ConversationUnavailable;
        if (!AssistantTurnPreparationBuilder.HasKnownProvenance(history)) return AssistantErrors.ConversationNotFound;
        var subjects = history.SelectMany(message => message.SubjectUserIds).Distinct().Order().ToArray();
        var memberSubjects = history.SelectMany(message => message.SubjectMemberIds ?? []).Distinct().Order().ToArray();
        // A changed context requires a fresh preflight; never acquire new account shares after conversation locks.
        if (!history.Select(message => message.Id).SequenceEqual(prepared.History.Select(message => message.Id))
            || !subjects.SequenceEqual(prepared.Subjects)
            || !memberSubjects.SequenceEqual(prepared.MemberSubjects))
        {
            return RequestErrors.InProgress;
        }

        var safe = await privacy.CheckAsync(actor.OwnerUserId, subjects, ct);
        if (safe.IsFailure) return safe;
        return await policy.CheckMemberSubjectsAsync(actor.Access, memberSubjects, ct);
    }
}
