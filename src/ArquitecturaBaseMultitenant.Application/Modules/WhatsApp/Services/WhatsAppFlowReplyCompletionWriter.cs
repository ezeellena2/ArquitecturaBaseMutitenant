using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Cierra la respuesta de un Flow en la UoW de <see cref="WhatsAppFlowReplyService"/>, y despierta el retiro que la esperaba.</summary>
internal sealed class WhatsAppFlowReplyCompletionWriter(WhatsAppConversationLinkWriter links, WhatsAppSuggestionWriter suggestions,
    IStructuredRecordSink sink, IWhatsAppMessageRepository messages, IWhatsAppFlowBindingRepository bindings,
    IWhatsAppFlowSessionReader sessions, WhatsAppFlowDeprecationTriggerIssuer triggers)
{
    /// <summary>Lo que pueden diferir los relojes de dos copias al decidir si un envío ya venció.</summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromMinutes(1);

    /// <summary>
    /// La respuesta sale de la cola en esta transacción: guardada, rechazada, agotada o sin reconocer. Si era la última que retenía el
    /// retiro de un Flow, deja la señal que lo mira (trabajo 13). Va último, porque toma los vínculos.
    /// </summary>
    internal async Task ReleaseAsync(Guid messageId, DateTime nowUtc, CancellationToken ct)
    {
        var reply = await messages.GetProcessingHintAsync(messageId, ct);
        // Con envíos vigentes ya tiene su señal para el último vencimiento. Uno que vence dentro del margen cuenta como vencido, porque otra
        // copia lo pudo mirar así y quedarse esperando solo esta respuesta.
        var dueUtc = nowUtc + ClockMargin;
        // Sin el contacto, porque se borró la cuenta, no se sabe a qué envíos retenía: se mira todo lo que venza hasta ahí.
        if (reply is not { WaId: { } waId, ChannelId: { } channelId })
        {
            await triggers.DueAsync(dueUtc, ct);
            return;
        }

        var waiting = await bindings.LockWaitingForReplyAsync(channelId, waId, reply.OccurredAtUtc, dueUtc, ct);
        if (waiting.Count == 0) return;
        var held = await sessions.ListHeldWithoutReplyAsync([.. waiting.Keys], messageId, dueUtc, ct);
        DateTime[] released = [.. waiting.Where(flow => !held.Contains(flow.Key)).Select(flow => flow.Value)];
        if (released.Length > 0) await triggers.DueAsync(released.Max(), ct);
    }

    internal async Task<Result> RecoverAsync(WhatsAppPendingFlowCapture pending, WhatsAppFlowSession session, CancellationToken ct)
    {
        var replay = await sink.TryReplayAsync(pending.Capture, pending.Files?.Fingerprints() ?? [], ct);
        if (replay.IsFailure && replay.Error.Type is ErrorType.Failure or ErrorType.ServiceUnavailable)
            return replay.Error;

        // Solo se cierra el chat original de la organización. No hay copia personal ni sugerencias para el teléfono.
        if (replay.IsSuccess && replay.Value is { } receipt)
            session.Complete(pending.ChatMessageId, receipt.RecordId, receipt.DisplayNumber);
        else
            session.Reject(pending.ChatMessageId, StructuredAnswerRules.InvalidResponseCode);
        return Result.Success();
    }

    internal async Task CompleteAsync(WhatsAppPendingFlowCapture pending, WhatsAppFlowSession session, StructuredRecordReceipt receipt,
        DateTime nowUtc, CancellationToken ct)
    {
        await links.CopyFormReplyAsync(pending.ConversationId, session.Id, receipt.Card, pending.OccurredAtUtc, pending.OriginalUserId, ct);
        suggestions.Save(pending.ConversationId, receipt, nowUtc);
        session.Complete(pending.ChatMessageId, receipt.RecordId, receipt.DisplayNumber);
    }
}
