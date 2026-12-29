using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>El último control antes de mandar una promoción de un chat: la persona pudo darse de baja con el mensaje ya en la cola.</summary>
internal sealed partial class WhatsAppCloudClient
{
    /// <summary>
    /// Último control de una promoción mandada desde un chat: la baja no saca lo que ya está en la cola. Lo reconoce por el
    /// mensaje guardado del chat, así que también vale para lo que encoló una versión anterior. Si no se puede leer, espera:
    /// Meta no recibió nada.
    /// </summary>
    private async Task<OutboxDeliveryReceipt?> CheckPromotionPostAsync(WhatsAppOutboundMessage message, Guid? organizationId,
        Guid? outboxMessageId, CancellationToken ct)
    {
        // Las de una difusión ya pasaron por su control y Plataforma no manda promociones.
        if (message.Kind != WhatsAppMessageKind.Template || message.BroadcastOrganizationId is not null || tenants is null
            || organizationId is not { } tenantId || outboxMessageId is not { } id) return null;
        try
        {
            var failure = await tenants.RunInScopeAsync(tenantId, (services, token) =>
                PromotionFailureAsync(services, id, token), ct);
            return failure is null ? null : Definitive(failure);
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return Retry(WhatsAppSendFailures.Unavailable);
        }
    }

    // Lecturas separadas: las plantillas y los chats van a vivir en bases distintas (ADR 0081).
    private static async Task<string?> PromotionFailureAsync(IServiceProvider services, Guid outboxMessageId, CancellationToken ct)
    {
        var contacts = services.GetRequiredService<IWhatsAppContactReader>();
        if (await contacts.FindChatTemplateAsync(outboxMessageId, ct) is not { } sent) return null;
        // Solo una plantilla de Utilidad queda exenta. Si se borró mientras esperaba en la cola, exigimos consentimiento.
        var template = await services.GetRequiredService<IWhatsAppTemplateReader>().FindAsync(false, sent.TemplateId, ct);
        if (template?.Category == WhatsAppTemplateCategory.Utility) return null;
        // Un contacto que ya no está tampoco acepta: no vale el valor por defecto del enum, que es Accepted.
        if (sent.CustomerId is { } customerId
            && (await contacts.ListConsentsAsync([customerId], ct)).TryGetValue(customerId, out var consent))
        {
            if (consent == WhatsAppConsent.Accepted) return null;
            if (consent == WhatsAppConsent.Unsubscribed) return WhatsAppSendFailures.ConsentWithdrawn;
        }
        return template is null ? WhatsAppErrors.TemplateNotFoundCode : WhatsAppSendFailures.ConsentWithdrawn;
    }
}
