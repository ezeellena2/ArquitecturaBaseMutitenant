using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Proyecta los adjuntos, las ubicaciones y los contactos compartidos de un chat de organización con la UoW de la entrada.</summary>
internal sealed class WhatsAppOrganizationInboundContentWriter(WhatsAppInboundMediaWriter attachments, WhatsAppFlowLocationWriter locations,
    WhatsAppChatPrefillWriter prefill)
{
    public string? Unprotect(string? cipher) => attachments.Unprotect(cipher);

    public Task RecordAttachmentAsync(WhatsAppMessage source, WhatsAppChatMessage message, Guid? organizationId, CancellationToken ct) =>
        attachments.RecordAsync(source, message, organizationId, ct);

    public Task<WhatsAppChatMessage?> RecordLocationAsync(WhatsAppInboundContext source, WhatsAppChat chat, Guid organizationId,
        DateTime occurredAtUtc, DateTime nowUtc, bool allowChatPrefill, CancellationToken ct) =>
        locations.RecordAsync(source, chat, organizationId, occurredAtUtc, nowUtc, ct, allowChatPrefill);

    public Task<WhatsAppChatMessage?> RecordContactAsync(WhatsAppInboundContext source, WhatsAppChat chat, Guid organizationId,
        DateTime occurredAtUtc, DateTime nowUtc, bool allowChatPrefill, CancellationToken ct) =>
        prefill.RecordContactAsync(source, chat, organizationId, occurredAtUtc, nowUtc, ct, allowChatPrefill);
}
