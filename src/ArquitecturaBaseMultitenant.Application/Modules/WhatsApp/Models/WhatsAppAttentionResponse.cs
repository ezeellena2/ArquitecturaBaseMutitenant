using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppInboxAttentionResponse(WhatsAppAttentionMode Mode, WhatsAppAttentionReturnRule ReturnRule,
    int? IdleMinutes, uint Version);

public sealed record WhatsAppAttentionResponse(WhatsAppInboxAttentionResponse Customers, WhatsAppInboxAttentionResponse Internal);
