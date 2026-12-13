using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Emite la respuesta libre de una persona dentro de la transacción del servicio: un número desconectado deja el chat para
/// leer (D7), pasadas las 24 horas hace falta una plantilla, y sin medio de pago Meta entrega los de servicio solo dentro de
/// los 1.000 gratis del mes (D1). Encola por el número que recibió la conversación y devuelve el mensaje del outbox.
/// Una plantilla sale en cualquier momento, pero solo si está aprobada en la cuenta de ese número y con medio de pago; una
/// Marketing, solo a un contacto que acepta promociones, y el botón «No recibir más» sale solo si se creó con él.
/// </summary>
internal sealed class WhatsAppReplyIssuer(IWhatsAppChannelRepository channels, ITimeZoneService zones, IOutbox outbox, IWhatsAppTemplateReader templates,
    IWhatsAppCustomerRepository customers, IOutboxValidityPolicy validity, TimeProvider clock)
{
    internal Task<Result<Guid>> IssueAsync(WhatsAppChatBase chat, string text, CancellationToken ct) =>
        IssueReplyAsync(chat, text, null, ct);

    internal Task<Result<Guid>> IssueFileAsync(WhatsAppChatBase chat, WhatsAppOutboundFile file, CancellationToken ct) =>
        IssueReplyAsync(chat, null, file, ct);

    internal async Task<Result<WhatsAppAssistantReplyWindow>> PrepareAssistantAsync(WhatsAppChat chat, CancellationToken ct)
    {
        var channel = await channels.GetAsync(chat.ChannelId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var allowed = await WhatsAppServiceReplyPolicy.VerifyAsync(channel, chat.WindowOpenUntilUtc, nowUtc, channels, zones, ct);
        if (allowed.IsFailure) return allowed.Error;
        var discardAfterUtc = await validity.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.BotAutoReply, nowUtc, ct, capAtUtc: allowed.Value);
        return new WhatsAppAssistantReplyWindow(channel!.Id, channel.PhoneNumberId, allowed.Value, discardAfterUtc);
    }

    internal Guid IssueAssistant(WhatsAppChat chat, WhatsAppAssistantReplyWindow window, string text,
        IReadOnlyList<WhatsAppReplyButton>? buttons, bool tracked, string? listButton = null, IReadOnlyList<WhatsAppReplyButton>? listRows = null)
    {
        var message = new WhatsAppOutboundMessage(window.PhoneNumberId, chat.WaId, string.Empty, string.Empty, [], Body: text,
            ReplyButtons: buttons, ReplyExpiresAtUtc: window.ReplyExpiresAtUtc, ChannelId: window.ChannelId,
            ListButton: listButton, ListRows: listRows, DeliveryExpiresAtUtc: window.DiscardAfterUtc, AssistantManaged: tracked);
        return outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message), options: message.QueueOptions(OutboxPriority.Reply, window.DiscardAfterUtc));
    }

    private async Task<Result<Guid>> IssueReplyAsync(WhatsAppChatBase chat, string? text, WhatsAppOutboundFile? file, CancellationToken ct)
    {
        var channel = await channels.GetAsync(chat.ChannelId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var allowed = await WhatsAppServiceReplyPolicy.VerifyAsync(channel, chat.WindowOpenUntilUtc, nowUtc, channels, zones, ct);
        if (allowed.IsFailure) return allowed.Error;
        var discardAfterUtc = await validity.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.ChatAndTemplates, nowUtc, ct, capAtUtc: allowed.Value);
        var message = new WhatsAppOutboundMessage(channel!.PhoneNumberId, chat.WaId, string.Empty, string.Empty, [], Body: text,
            ReplyExpiresAtUtc: allowed.Value, ChannelId: channel.Id, OrganizationId: file?.OrganizationId,
            FileId: file?.Id, FileKind: file?.Kind, FileCaption: file?.Caption,
            DeliveryExpiresAtUtc: file is null ? null : discardAfterUtc);
        return outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message), options: message.QueueOptions(OutboxPriority.Reply, discardAfterUtc));
    }

    internal async Task<Result<WhatsAppIssuedTemplateMessage>> IssueTemplateAsync(WhatsAppChatBase chat, bool platform, Guid templateId,
        IReadOnlyList<string> variables, CancellationToken ct)
    {
        if (await channels.GetAsync(chat.ChannelId, ct) is not { IsDisconnected: false } channel) return WhatsAppErrors.ConversationReadOnly;
        if (await templates.FindAsync(platform, templateId, ct) is not { HeaderFormat: null } template
            || !await templates.IsApprovedInAsync(channel.WabaId, template.MetaName, template.MetaLanguage, ct)) return WhatsAppErrors.TemplateNotApproved;
        var marketing = template.Category == WhatsAppTemplateCategory.Marketing;
        if (marketing && (chat is not WhatsAppChat { CustomerId: { } customerId }
            || (await customers.GetAsync(customerId, null, ct))?.Consent != WhatsAppConsent.Accepted)) return WhatsAppErrors.TemplateNotApproved;
        if (variables.Count != template.Variables.Count) return FieldErrors.Validation("variables", WhatsAppTexts.Get("WhatsApp.Validation.VariablesInvalid"));
        // Plantillas: exigen conexión sana, cuenta no restringida por Meta y medio de pago (error 131042).
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var effectiveStatus = channel.EffectiveStatus(nowUtc);
        if (effectiveStatus == WhatsAppNumberStatus.ReconnectRequired) return WhatsAppErrors.ConversationReconnectRequired;
        if (effectiveStatus == WhatsAppNumberStatus.Restricted)
            return WhatsAppErrors.ConversationNumberRestricted(channel.IsPermanentlyRestricted ? null : channel.RestrictedUntilUtc);
        if (effectiveStatus == WhatsAppNumberStatus.PaymentMissing) return WhatsAppErrors.ConversationPaymentRequired;
        var message = new WhatsAppOutboundMessage(channel.PhoneNumberId, chat.WaId, template.MetaName, template.MetaLanguage, variables,
            ChannelId: channel.Id, QuickReplyPayload: template.HasUnsubscribeButton ? BotButtons.Unsubscribe : null);
        var discardAfterUtc = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.ChatAndTemplates, nowUtc, ct);
        return new WhatsAppIssuedTemplateMessage(
            outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message), options: message.QueueOptions(OutboxPriority.Reply, discardAfterUtc)),
            template.Id,
            WhatsAppTemplateBase.Render(template.Body, variables));
    }
}

internal sealed record WhatsAppIssuedTemplateMessage(Guid OutboxMessageId, Guid TemplateId, string Text);

internal sealed record WhatsAppAssistantReplyWindow(Guid ChannelId, string PhoneNumberId, DateTime ReplyExpiresAtUtc, DateTime DiscardAfterUtc)
{
    public override string ToString() => nameof(WhatsAppAssistantReplyWindow);
}
