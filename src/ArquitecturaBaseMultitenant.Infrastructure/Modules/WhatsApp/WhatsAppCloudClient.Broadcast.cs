using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Lo propio de una difusión al mandar: justo antes de llamar a Meta comprueba que ese destinatario todavía pueda recibirla, y si algo la frena
/// pide mirar a su organización.
/// </summary>
internal sealed partial class WhatsAppCloudClient
{
    // El 131047 de Meta también se traduce a WindowClosed. Solo ExpiredCode acredita que nunca se hizo el POST.
    private static string ExpiredBeforePost(WhatsAppOutboundMessage message) =>
        message.BroadcastId is null ? WhatsAppSendFailures.WindowClosed : OutboxMessage.ExpiredCode;

    private async Task<OutboxDeliveryReceipt?> CheckBroadcastPostAsync(WhatsAppOutboundMessage message, Guid? organizationId,
        Guid? outboxMessageId, CancellationToken ct)
    {
        if (tenants is null || organizationId is not { } tenantId || tenantId != message.BroadcastOrganizationId
            || outboxMessageId is not { } id) return Definitive(WhatsAppSendFailures.ReadOnly);
        try
        {
            var result = await tenants.RunInScopeAsync(tenantId, (services, token) =>
                services.GetRequiredService<IWhatsAppBroadcastDeliveryService>().CheckAsync(id, message, token), ct);
            if (result.IsFailure) return Retry(WhatsAppSendFailures.Unavailable);
            var permit = result.Value;
            if (permit.DenialCode is { } code)
                return WhatsAppBroadcastPermit.Holds(code) ? OutboxDeliveryReceipt.Deferred(code) : Definitive(code);

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            // Todavía no se llamó a Meta, así que no salió nada: vuelve a la cola. Si otra copia ya la vio vencida, vale lo que anotó.
            if (permit.LeaseEndUtc is not { } lease || lease <= nowUtc) return OutboxDeliveryReceipt.Deferred(ReservationEndedCode);
            if (permit.UntilUtc is not { } end || end <= nowUtc || HasExpired(message, nowUtc))
                return Definitive(OutboxMessage.ExpiredCode);
            return null;
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return Retry(WhatsAppSendFailures.Unavailable);
        }
    }

    // Lo que frena a este mensaje suele frenar a los demás de su organización: pide mirarla para sacarlos de la cola (trabajo 12). Si no se
    // pudo pedir, el mensaje vuelve a los 30 segundos y lo pide de nuevo.
    private async Task RequestBroadcastReviewAsync(WhatsAppOutboundMessage message, CancellationToken ct)
    {
        if (tenants is null || message.BroadcastOrganizationId is not { } organizationId) return;
        try
        {
            await tenants.RunInScopeAsync(organizationId, (services, token) =>
                services.GetRequiredService<IWhatsAppBroadcastTriggerService>().RequestReviewAsync(token), ct);
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
        }
    }
}
