using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

internal sealed partial class WhatsAppCloudClient
{
    private const string FormNoticesModuleOffCode = "WhatsApp.Forms.ModuleOff";

    private async Task<OutboxDeliveryReceipt> SendFormNoticeAsync(WhatsAppOutboundMessage message, WhatsAppOutboundFormNotice notice,
        Guid? organizationId, WhatsAppChannelCredential channel, WhatsAppSendingChannelRow? row, CancellationToken ct)
    {
        if (tenants is null || row is null || organizationId is not { } organization || row.OrganizationId != organization
            || message.OrganizationId != organization || string.IsNullOrWhiteSpace(channel.Token))
            return Definitive(WhatsAppSendFailures.Rejected);

        object payload;
        try
        {
            var before = await tenants.RunInScopeAsync(organization,
                (services, token) => CheckFormNoticeAsync(services, organization, message, notice, row, token), ct);
            if (before is not null) return before;

            if (notice.DocumentId is { } documentId)
            {
                var (upload, name) = await tenants.RunInScopeAsync(organization,
                    (services, token) => UploadFormDocumentAsync(services, documentId, channel, token), ct);
                if (upload is null) return Definitive(WhatsAppSendFailures.Rejected);
                if (upload is not { Outcome: WhatsAppMediaOutcome.Success, MediaId: { } mediaId })
                    return upload.Outcome == WhatsAppMediaOutcome.Rejected ? Definitive(WhatsAppSendFailures.Rejected)
                        : Retry(WhatsAppSendFailures.Unavailable);

                var after = await tenants.RunInScopeAsync(organization,
                    (services, token) => CheckFormNoticeAfterUploadAsync(services, organization, message, notice, row, documentId, token), ct);
                if (after is not null) return after;
                payload = BuildFormDocumentPayload(message, mediaId, name!, options.Value.SendArgentineMobilesWithoutNine);
            }
            else
            {
                payload = BuildPayload(message, options.Value.SendArgentineMobilesWithoutNine);
            }
        }
        catch (Exception exception)
        {
            // La comprobación y /media son anteriores a /messages. Aún no se pudo producir una entrega.
            if (logger is not null) ExceptionLog.Write(logger, nameof(WhatsAppCloudClient), exception);
            return Retry(WhatsAppSendFailures.Unavailable);
        }
        return await SendPayloadAsync(message, channel, payload, ct);
    }

    private async Task<OutboxDeliveryReceipt?> CheckFormNoticeAfterUploadAsync(IServiceProvider services, Guid organization,
        WhatsAppOutboundMessage message, WhatsAppOutboundFormNotice notice, WhatsAppSendingChannelRow row, Guid documentId,
        CancellationToken ct)
    {
        var blocked = await CheckFormNoticeAsync(services, organization, message, notice, row, ct);
        if (blocked is not null) return blocked;
        return services.GetService<IStructuredFormDocumentSource>() is { } source && await source.CanDispatchAsync(documentId, ct)
            ? null : Definitive(WhatsAppSendFailures.NotAllowed);
    }

    private async Task<OutboxDeliveryReceipt?> CheckFormNoticeAsync(IServiceProvider services, Guid organization,
        WhatsAppOutboundMessage message, WhatsAppOutboundFormNotice notice, WhatsAppSendingChannelRow row, CancellationToken ct)
    {
        if (module is null || !await module.IsEnabledAsync(organization, ct)
            || !await services.GetRequiredService<IPlatformTenantFeatureAvailability>().IsBusinessModuleEnabledAsync(organization, "forms", ct))
            return OutboxDeliveryReceipt.Deferred(FormNoticesModuleOffCode);

        var guard = services.GetService<IStructuredNoticeDeliveryGuard>();
        // El aviso de una respuesta anulada o corregida mientras esperaba no sale: queda «No aplica».
        if (notice.RecordId is { } recordId && (guard is null || !await guard.IsRecordCurrentAsync(recordId, ct)))
            return Definitive(StructuredActionErrors.RecordNotCurrentCode);
        if (notice.OrganizationRoleId is { } roleId && (guard is null || !await guard.CanDeliverToRoleMemberAsync(roleId, notice.RecipientId, ct)))
            return Definitive(StructuredActionErrors.NoLongerInRoleCode);

        var chat = await services.GetRequiredService<IWhatsAppFormActionReader>().FindChatAsync(notice.ChatId, ct);
        if (chat is null || chat.ChannelId != row.Id || chat.WaId != message.To
            || notice.OrganizationRoleId.HasValue && chat.Inbox != WhatsAppInbox.Internal) return Definitive(WhatsAppSendFailures.NotAllowed);
        var recipient = chat.Inbox == WhatsAppInbox.Internal ? StructuredRecipient.Member(notice.RecipientId) : StructuredRecipient.Contact(notice.RecipientId);
        var targets = services.GetRequiredService<WhatsAppFormActionTargetResolver>();
        if (!await targets.MatchesAsync(chat, recipient, ct)
            || (notice.VerifiedCustomerAccountId is { } verifiedOwner && await targets.VerifiedAccountAsync(chat.WaId, ct) != verifiedOwner))
            return Definitive(WhatsAppSendFailures.NotAllowed);
        if (notice.Location is { } location && (guard is null || !await guard.CanDeliverLocationAsync(location.RecordId, location.AccountId, ct)))
            return Definitive(WhatsAppSendFailures.NotAllowed);

        if (notice.TemplateId is not { } templateId)
            return chat.WindowOpenUntilUtc > clock.GetUtcNow().UtcDateTime ? null : Definitive(WhatsAppSendFailures.WindowClosed);

        if (WhatsAppChannel.ResolveStatus(row.Status, row.RestrictedUntilUtc, row.IsPermanentlyRestricted, clock.GetUtcNow().UtcDateTime)
            != WhatsAppNumberStatus.Connected) return Definitive(WhatsAppSendFailures.ReadOnly);

        var templates = services.GetRequiredService<IWhatsAppTemplateReader>();
        if (await templates.FindAsync(false, templateId, ct) is not { } template || template.MetaName != message.TemplateName
            || template.MetaLanguage != message.Language || (template.HeaderFormat == WhatsAppTemplateHeaderFormat.Document) != notice.DocumentId.HasValue
            || !await templates.IsApprovedInAsync(row.WabaId, message.TemplateName, message.Language, ct))
            return Definitive(WhatsAppSendFailures.Rejected);
        if (template.Category == WhatsAppTemplateCategory.Marketing && (chat.CustomerId is not { } customer
            || (await services.GetRequiredService<IWhatsAppContactReader>().ListConsentsAsync([customer], ct)).GetValueOrDefault(customer)
                != WhatsAppConsent.Accepted)) return Definitive(WhatsAppSendFailures.NotAllowed);
        return null;
    }

    private static async Task<(WhatsAppMediaUploadResult? Upload, string? Name)> UploadFormDocumentAsync(IServiceProvider services,
        Guid documentId, WhatsAppChannelCredential channel, CancellationToken ct)
    {
        if (services.GetService<IStructuredFormDocumentSource>() is not { } source) return (null, null);
        var opened = await source.OpenAsync(documentId, ct);
        if (opened.IsFailure) return (null, null);
        var file = opened.Value;
        await using var stream = file.Content;
        if (!string.Equals(file.MediaType, "application/pdf", StringComparison.OrdinalIgnoreCase)) return (null, null);
        var media = services.GetRequiredService<IWhatsAppMediaClient>();
        return (await media.UploadAsync(channel.PhoneNumberId, channel.Token!, stream, file.MediaType, file.FileName, ct), file.FileName);
    }

    internal static object BuildFormDocumentPayload(WhatsAppOutboundMessage message, string mediaId, string name, bool argentinaWithoutNine) =>
        message.Body is not null
            ? BuildFilePayload(message with { FileKind = WhatsAppMediaKind.Document, FileCaption = message.Body }, mediaId, name, argentinaWithoutNine)
            : BuildTemplatePayload(message, RecipientOf(message, argentinaWithoutNine), mediaId, name);
}
