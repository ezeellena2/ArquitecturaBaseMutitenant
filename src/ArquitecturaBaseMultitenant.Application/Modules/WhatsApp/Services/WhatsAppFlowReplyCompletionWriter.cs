using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFlowReplyCompletionWriter(WhatsAppConversationLinkWriter links, WhatsAppSuggestionWriter suggestions,
    IStructuredRecordSink sink)
{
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
