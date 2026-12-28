using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;

/// <summary>Prepara los avisos de seguridad y cambios de cuenta para enviarlos por correo. Renderiza el texto localizado y lo encola en el outbox dentro del caso de uso con su plazo vigente.</summary>
internal sealed class EmailAccountNoticeChannel(IEmailTemplateRenderer templates, IOutbox outbox,
    IOutboxValidityPolicy validity, TimeProvider clock) : IAccountNoticeChannel
{
    public string Key => OutboxChannel.Email;
    public LoginMethodType MethodType => LoginMethodType.Email;

    public async Task<Guid?> EnqueueAsync(Guid? userId, string destination, AccountNotice notice, CultureProfile culture,
        CancellationToken cancellationToken)
    {
        var discardAfterUtc = await validity.ResolveNoticeDeadlineUtcAsync(notice, clock.GetUtcNow().UtcDateTime, cancellationToken);
        var message = await templates.RenderAccountNoticeAsync(destination, notice, culture, cancellationToken);
        if (notice is AccountNotice.DataExportReady)
            message = message with { DispatchPolicy = AccountNotice.DataExportReady.PolicyKey };
        return outbox.Enqueue(Key, JsonSerializer.Serialize(message), userId,
            new OutboxEnqueueOptions(DiscardAfterUtc: discardAfterUtc)
            {
                SuppressAmbientTenant = notice.IsAboutDeletion || notice is AccountNotice.DataExportReady,
            });
    }
}
