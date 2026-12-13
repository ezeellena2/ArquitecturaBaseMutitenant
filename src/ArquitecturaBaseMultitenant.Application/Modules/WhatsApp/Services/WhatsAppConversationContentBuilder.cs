using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppConversationContentBuilder(WhatsAppFormCardBuilder forms, WhatsAppAssistantLabelResolver assistants,
    WhatsAppDocumentPrefillBuilder documents)
{
    internal async Task<PagedResult<WhatsAppChatMessageResponse>> PageAsync(WhatsAppInbox? inbox, Guid chatId,
        PagedResult<WhatsAppChatMessageResponse> page, CancellationToken ct)
    {
        var names = await assistants.ForMessagesAsync(page.Items, inbox, ct);
        var enriched = await forms.EnrichPageAsync(page.Map(message => Named(message, names)), ct);
        return enriched.WithItems(await documents.EnrichAsync(inbox, chatId, enriched.Items, ct));
    }

    internal async Task<WhatsAppChatMessageResponse> MessageAsync(WhatsAppInbox? inbox, Guid chatId,
        WhatsAppChatMessageResponse message, CancellationToken ct)
    {
        var names = await assistants.ForMessagesAsync([message], inbox, ct);
        var enriched = await forms.EnrichMessageAsync(Named(message, names), ct);
        return (await documents.EnrichAsync(inbox, chatId, [enriched], ct))[0];
    }

    internal Task<IReadOnlyDictionary<Guid, string>> CurrentAsync(IReadOnlyList<WhatsAppConversationRow> rows, CancellationToken ct) =>
        assistants.CurrentAsync(rows, ct);

    private static WhatsAppChatMessageResponse Named(WhatsAppChatMessageResponse message,
        IReadOnlyDictionary<Guid, WhatsAppMessageActionLabel> names) =>
        message.AssistantActionId is { } id && names.GetValueOrDefault(id) is { } label
            ? message with
            {
                AssistantActionId = label.HideAction ? null : id,
                AssistantName = label.Name,
                DocumentAction = label.DocumentAction,
            }
            : message;
}
