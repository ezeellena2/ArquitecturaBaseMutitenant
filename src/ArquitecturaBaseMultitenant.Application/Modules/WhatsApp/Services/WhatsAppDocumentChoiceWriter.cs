using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Valida al remitente antes de aplicar una opción de documento o de la lista del número.</summary>
internal sealed class WhatsAppDocumentChoiceWriter(IStructuredDocumentChoiceSink choices, WhatsAppModulePolicy modules,
    WhatsAppDocumentMenuWriter menu)
{
    internal async Task<bool> TryApplyAsync(WhatsAppChat chat, WhatsAppInboundChannel channel, string? payload,
        bool wasAssistant, DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppDocumentChoicePayload.TryRead(payload, out var documentId, out var position)) return false;
        if (!wasAssistant || chat is not { AttentionMode: WhatsAppAttentionMode.Assistant, AssistantTeamMenuOutboxId: null }
            || channel.Id != chat.ChannelId || !chat.IsWindowOpen(nowUtc) || !await modules.IsAssistantCurrentEnabledAsync(ct)) return true;

        var sender = chat.Inbox switch
        {
            WhatsAppInbox.Internal when chat.MemberUserId is { } userId => StructuredRecipient.Member(userId),
            WhatsAppInbox.Customers when chat.CustomerId is { } contactId => StructuredRecipient.Contact(contactId),
            _ => null,
        };
        if (sender is not null && !await menu.TryChooseAsync(chat, channel, sender, documentId, position, nowUtc, ct))
            await choices.ChooseAsync(new(documentId, position, channel.Id, chat.Id, channel.CompanyId, sender), ct);
        return true;
    }
}
