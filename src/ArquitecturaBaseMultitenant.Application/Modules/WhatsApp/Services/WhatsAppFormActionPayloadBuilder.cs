using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormActionPayloadBuilder(IWhatsAppChannelRepository channels, IWhatsAppTemplateReader templates,
    IWhatsAppContactReader contacts, WhatsAppFormActionTargetResolver targets, IOutboxValidityPolicy validity, ITimeZoneService zones)
{
    internal static IReadOnlyCollection<WhatsAppTemplateCategory> Categories { get; } =
        [WhatsAppTemplateCategory.Utility, WhatsAppTemplateCategory.Marketing];

    internal async Task<Result<PreparedWhatsAppFormNotice>> BuildAsync(StructuredActionMessage message, WhatsAppChat chat,
        Guid organization, DateTime nowUtc, CancellationToken ct)
    {
        if (await channels.GetAsync(chat.ChannelId, ct) is not { IsDisconnected: false } channel || channel.OrganizationId != organization)
            return StructuredActionErrors.NoConversation;

        var open = await WhatsAppServiceReplyPolicy.VerifyAsync(channel, chat.WindowOpenUntilUtc, nowUtc, channels, zones, ct);
        var useText = open.IsSuccess && !string.IsNullOrWhiteSpace(message.Text);
        if (!useText && message.Template is null)
            return open.IsFailure && open.Error.Code != WhatsAppErrors.ConversationWindowClosed.Code ? open.Error : StructuredActionErrors.WindowClosed;

        WhatsAppTemplateRow? template = null;
        var text = message.Text;
        if (!useText)
        {
            template = await ResolveTemplateAsync(message, chat, channel, nowUtc, ct);
            if (template is null) return StructuredActionErrors.TemplateUnavailable;
            text = WhatsAppTemplateBase.Render(template.Body, message.Template!.Variables);
        }
        if (text.Length > (useText && message.Document is not null ? WhatsAppTextLimits.ChatFileCaption : WhatsAppTextLimits.MessageText))
            return StructuredActionErrors.TemplateUnavailable;

        var expiry = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.ChatAndTemplates, nowUtc, ct,
            capAtUtc: useText ? open.Value : null);
        var verifiedOwner = chat.Inbox == WhatsAppInbox.Customers ? await targets.VerifiedAccountAsync(chat.WaId, ct) : null;
        var route = new WhatsAppOutboundFormNotice(chat.Id, (message.Recipient.UserId ?? message.Recipient.ContactId)!.Value,
            template?.Id, message.Document?.FileId, useText ? message.Location : null, verifiedOwner, message.OrganizationRoleId,
            message.RecordId);
        var payload = new WhatsAppOutboundMessage(channel.PhoneNumberId, chat.WaId, template?.MetaName ?? string.Empty,
            template?.MetaLanguage ?? string.Empty, template is null ? [] : message.Template!.Variables,
            Body: useText ? text : null, ReplyExpiresAtUtc: useText ? open.Value : null, ChannelId: channel.Id,
            QuickReplyPayload: template?.HasUnsubscribeButton == true ? BotButtons.Unsubscribe : null,
            OrganizationId: organization, DeliveryExpiresAtUtc: expiry, FormNotice: route);
        return new PreparedWhatsAppFormNotice(payload, text, expiry);
    }

    private async Task<WhatsAppTemplateRow?> ResolveTemplateAsync(StructuredActionMessage message, WhatsAppChat chat, WhatsAppChannel channel,
        DateTime nowUtc, CancellationToken ct)
    {
        if (channel.EffectiveStatus(nowUtc) != WhatsAppNumberStatus.Connected
            || await templates.FindAsync(false, message.Template!.TemplateId, ct) is not { } template
            || !Categories.Contains(template.Category)
            || (template.HeaderFormat == WhatsAppTemplateHeaderFormat.Document) != (message.Document is not null)
            || template.Variables.Count != message.Template.Variables.Count
            || message.Template.Variables.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > WhatsAppTextLimits.TemplateVariable
                || value.Any(character => character is '\r' or '\n' or '\t'))
            || !await templates.IsApprovedInAsync(channel.WabaId, template.MetaName, template.MetaLanguage, ct)) return null;

        if (template.Category == WhatsAppTemplateCategory.Marketing && (chat.CustomerId is not { } customerId
            || (await contacts.ListConsentsAsync([customerId], ct)).GetValueOrDefault(customerId) != WhatsAppConsent.Accepted)) return null;
        return template;
    }
}

internal sealed record PreparedWhatsAppFormNotice(WhatsAppOutboundMessage Payload, string Text, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(PreparedWhatsAppFormNotice);
}
