using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppInboxAttentionSettings(WhatsAppAttentionMode Mode, WhatsAppAttentionReturnRule ReturnRule,
    int? IdleMinutes, uint Version)
{
    internal static WhatsAppInboxAttentionSettings From(WhatsAppInboxAttention settings) =>
        new(settings.Mode, settings.ReturnRule, settings.IdleMinutes, settings.Version);
}

public sealed record WhatsAppAttentionSettings(WhatsAppInboxAttentionSettings Customers, WhatsAppInboxAttentionSettings Internal);

public sealed record WhatsAppAttentionSettingsRow(WhatsAppInboxAttentionSettings Customers, WhatsAppInboxAttentionSettings Internal)
{
    public static WhatsAppAttentionSettingsRow From(IReadOnlyList<WhatsAppInboxAttention> rows) =>
        new(Find(rows, WhatsAppInbox.Customers), Find(rows, WhatsAppInbox.Internal));

    private static WhatsAppInboxAttentionSettings Find(IReadOnlyList<WhatsAppInboxAttention> rows, WhatsAppInbox inbox) =>
        WhatsAppInboxAttentionSettings.From(rows.SingleOrDefault(row => row.Inbox == inbox) ?? WhatsAppInboxAttention.Create(inbox));
}
