using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Messaging;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve los avisos de cuenta que pueden enviarse con una plantilla de WhatsApp.</summary>
internal sealed class WhatsAppAccountNoticeChannel(IWhatsAppChannelSettings settings, IWhatsAppTemplateRenderer templates,
    IOutbox outbox, IOutboxValidityPolicy validity, TimeProvider clock) : IAccountNoticeChannel
{
    public string Key => "whatsapp";
    public LoginMethodType MethodType => LoginMethodType.Phone;
    public async Task<Guid?> EnqueueAsync(Guid? userId, string destination, AccountNotice notice, CultureProfile culture, CancellationToken cancellationToken)
    {
        if (notice is AccountNotice.OperatorInvited or AccountNotice.DataExportReady
            || !(await settings.GetSnapshotAsync(cancellationToken)).IsEnabled) return null;
        var message = await templates.RenderNoticeAsync(destination, notice, culture, cancellationToken);
        if (message is null) return null;
        var discardAfterUtc = await validity.ResolveNoticeDeadlineUtcAsync(notice, clock.GetUtcNow().UtcDateTime, cancellationToken);
        return outbox.Enqueue(Key, JsonSerializer.Serialize(message), userId,
            message.QueueOptions(OutboxPriority.Notice, discardAfterUtc) with { SuppressAmbientTenant = notice.IsAboutDeletion });
    }
}
