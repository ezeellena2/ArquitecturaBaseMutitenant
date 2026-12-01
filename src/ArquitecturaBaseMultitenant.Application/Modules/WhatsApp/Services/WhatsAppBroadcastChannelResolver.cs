using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El número que manda una difusión: el primero conectado de la organización cuya cuenta de WhatsApp tiene la plantilla
/// aprobada. Si solo la tienen números sin medio de pago, PaymentRequired; si ninguno, NotApproved. La plantilla tiene que ser
/// Marketing y haberse creado con «No recibir más» (KAN-45): una Utility que Meta pasó a Marketing no tiene el botón y no sirve
/// para difusiones, ni al crearlas ni al mandarlas; en una conversación sí.
/// </summary>
internal sealed class WhatsAppBroadcastChannelResolver(IWhatsAppChannelReader channels, IWhatsAppTemplateReader templates)
{
    internal Task<WhatsAppTemplateRow?> FindTemplateAsync(Guid templateId, CancellationToken ct) => templates.FindAsync(false, templateId, ct);

    internal async Task<Result<WhatsAppSendingChannelRow>> ResolveAsync(WhatsAppTemplateRow template, CancellationToken ct)
    {
        if (template.Category != WhatsAppTemplateCategory.Marketing) return WhatsAppErrors.TemplateNotApproved;
        if (!template.HasUnsubscribeButton) return WhatsAppErrors.BroadcastTemplateWithoutUnsubscribe;
        var paymentMissing = false;
        foreach (var account in await channels.ListTemplateAccountsAsync(platform: false, ct))
        {
            if (!await templates.IsApprovedInAsync(account.WabaId, template.MetaName, template.MetaLanguage, ct)
                || await channels.FindSendingAsync(account.ChannelId, string.Empty, ct) is not { } channel) continue;
            if (channel.Status == WhatsAppNumberStatus.Connected) return channel;
            paymentMissing |= channel.Status == WhatsAppNumberStatus.PaymentMissing;
        }
        return paymentMissing ? WhatsAppErrors.ConversationPaymentRequired : WhatsAppErrors.TemplateNotApproved;
    }
}
