using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppInboxAttentionSettings(WhatsAppAttentionMode Mode, WhatsAppAttentionReturnRule ReturnRule,
    int? IdleMinutes, uint Version)
{
    internal static WhatsAppInboxAttentionSettings From(WhatsAppInboxAttention settings) =>
        new(settings.Mode, settings.ReturnRule, settings.IdleMinutes, settings.Version);
}

public sealed record WhatsAppAttentionSettings(WhatsAppInboxAttentionSettings Customers, WhatsAppInboxAttentionSettings Internal);
