using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFlowReplyCompletionWriter(WhatsAppConversationLinkWriter links, WhatsAppSuggestionWriter suggestions)
{
    internal async Task CompleteAsync(WhatsAppPendingFlowCapture pending, WhatsAppFlowSession session, StructuredRecordReceipt receipt,
        DateTime nowUtc, CancellationToken ct)
    {
        await links.CopyFormReplyAsync(pending.ConversationId, session.Id, receipt.Card, pending.OccurredAtUtc, pending.OriginalUserId, ct);
        suggestions.Save(pending.ConversationId, receipt, nowUtc);
        session.Complete(pending.ChatMessageId, receipt.RecordId, receipt.DisplayNumber);
    }
}
