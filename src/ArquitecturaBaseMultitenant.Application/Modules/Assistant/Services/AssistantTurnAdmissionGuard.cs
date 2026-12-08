using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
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
    IAssistantTurnNotifier notifier)
{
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

    internal async Task<Result> RevalidateHistoryAsync(Guid conversationId, AssistantTurnPreparation prepared, CancellationToken ct)
    {
        var actor = prepared.Actor;
        var history = await turns.ListHistoryPrivacyAsync(actor.OwnerUserId, actor.Access, conversationId, ct);
        if (!AssistantTurnPreparationBuilder.IsReadable(history)) return AssistantErrors.ConversationUnavailable;
        if (!AssistantTurnPreparationBuilder.HasKnownProvenance(history)) return AssistantErrors.ConversationNotFound;
        var subjects = history.SelectMany(message => message.SubjectUserIds).Distinct().Order().ToArray();
        // A changed context requires a fresh preflight; never acquire new account shares after conversation locks.
        if (!history.Select(message => message.Id).SequenceEqual(prepared.History.Select(message => message.Id))
            || !subjects.SequenceEqual(prepared.Subjects))
        {
            return RequestErrors.InProgress;
        }

        return await privacy.CheckAsync(actor.OwnerUserId, subjects, ct);
    }
}
