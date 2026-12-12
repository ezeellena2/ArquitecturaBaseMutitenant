using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppConversationContentBuilder(WhatsAppFormCardBuilder forms, WhatsAppAssistantLabelResolver assistants)
{
    internal async Task<PagedResult<WhatsAppChatMessageResponse>> PageAsync(PagedResult<WhatsAppChatMessageResponse> page, CancellationToken ct)
    {
        var names = await assistants.ForMessagesAsync(page.Items, ct);
        return await forms.EnrichPageAsync(page.Map(message => Named(message, names)), ct);
    }

    internal async Task<WhatsAppChatMessageResponse> MessageAsync(WhatsAppChatMessageResponse message, CancellationToken ct)
    {
        var names = await assistants.ForMessagesAsync([message], ct);
        return await forms.EnrichMessageAsync(Named(message, names), ct);
    }

    internal Task<IReadOnlyDictionary<Guid, string>> CurrentAsync(IReadOnlyList<WhatsAppConversationRow> rows, CancellationToken ct) =>
        assistants.CurrentAsync(rows, ct);

    private static WhatsAppChatMessageResponse Named(WhatsAppChatMessageResponse message, IReadOnlyDictionary<Guid, string> names) =>
        message.AssistantActionId is { } id ? message with { AssistantName = names.GetValueOrDefault(id) } : message;
}
