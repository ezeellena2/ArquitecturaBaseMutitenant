using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;

/// <summary>
/// Adapta los mensajes de correo del outbox al transporte configurado y traduce cómo terminó cada intento a la cola (N5, N8 y
/// ADR 0066): lo que no salió vuelve a pendiente, un rechazo definitivo falla y lo que pudo haber llegado queda «Sin
/// confirmar». El dispatcher le entrega un payload ya descifrado fuera del request original. El remitente es el de «Nombre y
/// correos» de Plataforma (273), leído antes de cada envío: si no se puede leer, no salió nada y se vuelve a probar.
/// </summary>
internal sealed class EmailChannelSender(IEmailTransport transport, IPlatformSettingsReader? settings = null, TenantJobRunner? tenantRunner = null)
    : IChannelReceiptSender
{
    internal const string NotSentCode = "Email.Smtp.NotSent";
    internal const string CredentialsRejectedCode = "Email.Smtp.CredentialsRejected";
    internal const string RecipientRejectedCode = "Email.Smtp.RecipientRejected";
    internal const string RejectedCode = "Email.Smtp.Rejected";
    internal const string UncertainCode = "Email.Smtp.Uncertain";
    internal const string AttachmentUnavailableCode = "Email.Attachment.Unavailable";

    public string Key => OutboxChannel.Email;

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken) =>
        SendWithReceiptAsync(payload, organizationId: null, cancellationToken);

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, CancellationToken cancellationToken) => DeliverAsync(payload, organizationId, null, cancellationToken);

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId, CancellationToken cancellationToken) =>
        DeliverAsync(payload, organizationId, messageId, cancellationToken);

    private async Task<OutboxDeliveryReceipt> DeliverAsync(string payload, Guid? organizationId, Guid? id, CancellationToken cancellationToken)
    {
        EmailMessage? message;
        try { message = JsonSerializer.Deserialize<EmailMessage>(payload); }
        catch (JsonException) { message = null; }
        // Un payload que no se puede leer no sale nunca: falla sin llamar al servidor.
        if (message is null) return OutboxDeliveryReceipt.Rejected(RejectedCode, retryable: false);
        if (settings is not null)
        {
            try { message = message with { FromName = (await settings.FindBrandingAsync(cancellationToken)).SenderName }; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Todavía no se llamó al servidor: no salió nada.
                return OutboxDeliveryReceipt.Rejected(NotSentCode, retryable: true);
            }
        }
        if (message.DispatchPolicy is { } policy
            && await ValidateDispatchAsync(policy, id, organizationId, message.To, cancellationToken) is { } rejection)
            return rejection;
        // Sin organización no hay de dónde leer el logo: sale con el nombre.
        if (message.OrganizationLogo && (tenantRunner is null || organizationId is null)) message = message with { OrganizationLogo = false };
        // Un correo de solo texto sale directo; el de un aviso de Formularios antes mira, con su organización, que la respuesta siga vigente.
        if (message.Attachments is not { Count: > 0 } && message.NoticeLocation is null && message.NoticeRole is null
            && !message.OrganizationLogo && (message.NoticeRecordId is null || tenantRunner is null || organizationId is null))
            return Receipt(await transport.SendAsync(message, cancellationToken));
        if (tenantRunner is null || organizationId is not { } tenant)
            return OutboxDeliveryReceipt.Rejected(message.NoticeRole is null ? AttachmentUnavailableCode : StructuredActionErrors.NoLongerInRoleCode,
                retryable: false);

        var prepared = new List<EmailAttachment>(message.Attachments?.Count ?? 0);
        OrganizationLetterhead? letterhead = null;
        try
        {
            try
            {
                var issue = await tenantRunner.RunInScopeAsync(tenant, async (services, ct) =>
                {
                    var rejected = await PrepareAsync(services, message, prepared, ct);
                    if (rejected is null && message.OrganizationLogo)
                        letterhead = await services.GetRequiredService<OrganizationLetterheadBuilder>().BuildAsync(ct);
                    return rejected;
                }, cancellationToken);
                if (issue is not null) return OutboxDeliveryReceipt.Rejected(issue, retryable: false);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Una lectura de despacho o la copia del adjunto falló antes de entregar el correo al transporte.
                return OutboxDeliveryReceipt.Rejected(NotSentCode, retryable: true);
            }

            if (letterhead is not null) message = EmailTemplateRenderer.WithOrganizationLogo(message, letterhead);
            return Receipt(await transport.SendAsync(message with { Attachments = prepared }, cancellationToken));
        }
        finally
        {
            foreach (var file in prepared) await file.Content!.DisposeAsync();
        }
    }

    private async Task<OutboxDeliveryReceipt?> ValidateDispatchAsync(string policy, Guid? id, Guid? organizationId,
        string destination, CancellationToken ct)
    {
        try
        {
            if (id is null || tenantRunner is null || !await tenantRunner.RunInScopeAsync(null, (services, token) =>
                CheckAsync(services, policy, id.Value, organizationId, destination, token), ct))
                return OutboxDeliveryReceipt.Rejected(OutboxMessage.RevokedCode, retryable: false);
            return null;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // El transporte todavía no fue invocado.
            return OutboxDeliveryReceipt.Rejected(NotSentCode, retryable: true);
        }
    }

    private static async Task<bool> CheckAsync(IServiceProvider services, string policy, Guid messageId, Guid? organizationId,
        string address, CancellationToken ct) =>
        services.GetServices<IEmailDispatchPolicy>().SingleOrDefault(item => item.Key == policy) is { } guard
        && await guard.AllowsAsync(messageId, organizationId, address, ct);

    private static async Task<string?> PrepareAsync(IServiceProvider services, EmailMessage message, List<EmailAttachment> prepared, CancellationToken ct)
    {
        var guard = services.GetService<IStructuredNoticeDeliveryGuard>();
        // Lo primero: el aviso de una respuesta anulada o corregida no sale, tenga o no adjunto.
        if (message.NoticeRecordId is { } recordId && (guard is null || !await guard.IsRecordCurrentAsync(recordId, ct)))
            return StructuredActionErrors.RecordNotCurrentCode;
        var attachmentsReady = message.Attachments is not { Count: > 0 } attachments || await OpenAttachmentsAsync(services, attachments, prepared, ct);
        var locationReady = message.NoticeLocation is not { } point
            || guard is not null && await guard.CanDeliverLocationAsync(point.RecordId, point.LocationAccountId, ct);
        if (message.NoticeRole is { } role && (guard is null || !await guard.CanDeliverToRoleMemberAsync(role.RoleId, role.UserId, ct)))
            return StructuredActionErrors.NoLongerInRoleCode;
        return attachmentsReady && locationReady ? null : AttachmentUnavailableCode;
    }

    private static async Task<bool> OpenAttachmentsAsync(IServiceProvider services, IReadOnlyList<EmailAttachment> documents,
        List<EmailAttachment> prepared, CancellationToken ct)
    {
        if (services.GetService<IStructuredFormDocumentSource>() is not { } source) return false;
        foreach (var document in documents)
        {
            var opened = await source.OpenAsync(document.FileId, ct);
            if (opened.IsFailure) return false;
            await using var file = opened.Value.Content;
            if (opened.Value.MediaType != FileMediaTypes.Pdf || document.MediaType != opened.Value.MediaType) return false;
            var buffer = PrivateFileBuffer.Create();
            try
            {
                await file.CopyToAsync(buffer, ct);
                buffer.Position = 0;
                prepared.Add(document with { FileName = opened.Value.FileName, Content = buffer });
            }
            catch
            {
                await buffer.DisposeAsync();
                throw;
            }
        }
        return true;
    }

    private static OutboxDeliveryReceipt Receipt(EmailSendOutcome outcome) =>
        outcome switch
        {
            EmailSendOutcome.Sent => OutboxDeliveryReceipt.Accepted(),
            EmailSendOutcome.NotSent => OutboxDeliveryReceipt.Rejected(NotSentCode, retryable: true),
            EmailSendOutcome.CredentialsRejected => OutboxDeliveryReceipt.Rejected(CredentialsRejectedCode, retryable: true),
            EmailSendOutcome.RecipientRejected => OutboxDeliveryReceipt.Rejected(RecipientRejectedCode, retryable: false),
            EmailSendOutcome.Rejected => OutboxDeliveryReceipt.Rejected(RejectedCode, retryable: false),
            // Uncertain y cualquier resultado que esta versión no conozca: no se repite.
            _ => OutboxDeliveryReceipt.Uncertain(UncertainCode),
        };

    public async Task SendAsync(string payload, CancellationToken cancellationToken)
    {
        var receipt = await SendWithReceiptAsync(payload, cancellationToken);
        if (!receipt.IsAccepted) throw new InvalidOperationException(receipt.SafeCode);
    }
}
