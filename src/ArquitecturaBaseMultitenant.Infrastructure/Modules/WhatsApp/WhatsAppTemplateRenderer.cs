using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>Prepara los parámetros de plantillas disponibles y omite los avisos sin plantilla de WhatsApp.</summary>
internal sealed class WhatsAppTemplateRenderer(IWhatsAppChannelSettings settings, WhatsAppTemplateCatalog catalog,
    DisplayFormatter formatter, IPublicOrigin origin) : IWhatsAppTemplateRenderer
{
    public async ValueTask<WhatsAppOutboundMessage> RenderCodeAsync(string destination, string code, int lifetimeMinutes,
        CultureProfile culture, CancellationToken ct)
    {
        if (lifetimeMinutes != 10) throw new InvalidOperationException("Authentication template requires a ten-minute code lifetime.");
        var channel = await settings.GetSnapshotAsync(ct);
        return Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "LoginCode", culture, [code], code);
    }
    public async Task<WhatsAppOutboundMessage> RenderInvitationAsync(string destination, InvitationNotice notice, CultureProfile culture, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var channel = await settings.GetSnapshotAsync(ct);
        var context = await formatter.CreateAsync(culture.Entry.Code, notice.TimeZoneId, ct);
        return Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "Invitation", culture,
            [notice.InviterName, notice.OrganizationName, formatter.FormatDate(notice.ExpiresAtUtc, context)], UrlSuffix(notice.ActionUrl));
    }
    public async Task<WhatsAppOutboundMessage?> RenderNoticeAsync(string destination, AccountNotice notice, CultureProfile culture, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var channel = await settings.GetSnapshotAsync(ct);
        WhatsAppOutboundMessage? message = notice switch
        {
            AccountNotice.LoginMethodChanged changed => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "LoginMethodChanged", culture,
                await MethodChangeParametersAsync(changed, culture, ct)),
            AccountNotice.ReviewLoginMethods review => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "ReviewLoginMethods", culture, [review.OrganizationName]),
            AccountNotice.OrganizationApproved approved => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "OrganizationApproved", culture, [approved.OrganizationName]),
            AccountNotice.OrganizationRejected rejected => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "OrganizationRejected", culture, [rejected.OrganizationName]),
            AccountNotice.PublicPageModerated moderated => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "PublicPageModerated", culture,
                [moderated.OrganizationName, WhatsAppTexts.Get(moderated.IsBlocked ? "Page.Blocked" : "Page.Allowed", culture)]),
            AccountNotice.DeletionRequested deletion => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination,
                !deletion.RequestedByPlatform ? "DeletionRequested" : deletion.CanCancel ? "DeletionRequestedByPlatform" : "DeletionRequestedSuspended", culture,
                deletion.RequestedByPlatform && !deletion.CanCancel
                    ? [formatter.FormatDate(deletion.ScheduledForUtc, await formatter.CreateAsync(culture.Entry.Code, deletion.TimeZoneId, ct)), Support(deletion.SupportEmail?.DisplayValue, culture)]
                    : [formatter.FormatDate(deletion.ScheduledForUtc, await formatter.CreateAsync(culture.Entry.Code, deletion.TimeZoneId, ct))]),
            AccountNotice.DeletionCancelled => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "DeletionCancelled", culture, []),
            AccountNotice.AccountDeleted => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "AccountDeleted", culture, []),
            AccountNotice.RecoveryReceived => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "RecoveryReceived", culture, []),
            AccountNotice.RecoveryApproved approved => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "RecoveryApproved", culture, [], UrlSuffix(approved.ActionUrl)),
            AccountNotice.RecoveryRejected => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "RecoveryRejected", culture, []),
            AccountNotice.RecoveryRequested requested => Message(channel.PhoneNumberId, channel.PlatformChannelId, destination, "RecoveryRequested", culture, [Support(requested.SupportEmail?.DisplayValue, culture)]),
            AccountNotice.OperatorInvited or AccountNotice.ModuleRequestDecided or AccountNotice.DataExportReady => null,
            _ => throw new ArgumentOutOfRangeException(nameof(notice)),
        };
        return message;
    }
    private static string Support(string? email, CultureProfile culture) => email ?? WhatsAppTexts.Get("Support.Contact", culture);
    private async Task<IReadOnlyList<string>> MethodChangeParametersAsync(AccountNotice.LoginMethodChanged changed, CultureProfile culture, CancellationToken ct)
    {
        var context = await formatter.CreateAsync(culture.Entry.Code, changed.TimeZoneId, ct);
        return [WhatsAppTexts.Get("MethodChange." + changed.Change, culture), changed.MaskedMethod,
            WhatsAppTexts.Format("Notice.OccurredAt", culture, formatter.FormatDate(changed.OccurredAtUtc, context), formatter.FormatTime(changed.OccurredAtUtc, context))];
    }
    private WhatsAppOutboundMessage Message(string? phoneNumberId, Guid? channelId, string destination, string key,
        CultureProfile culture, IReadOnlyList<string> parameters, string? button = null)
    {
        var definition = catalog.Get(key);
        if (parameters.Count != definition.BodyParameters || (definition.HasUrlButton || definition.IsAuthentication) != (button is not null))
            throw new InvalidOperationException("Template parameter contract mismatch.");
        var language = culture.ResourceLanguages.FirstOrDefault(value => value is "es" or "en") ?? "es";
        var message = new WhatsAppOutboundMessage(phoneNumberId ?? throw new InvalidOperationException("WhatsApp unavailable."),
            destination, definition.Name, language, parameters, button, definition.IsAuthentication, ChannelId: channelId);
        message.Validate();
        return message;
    }
    private string UrlSuffix(string actionUrl)
    {
        var configured = origin.Value ?? throw new InvalidOperationException("Public origin required.");
        if (!Uri.TryCreate(actionUrl, UriKind.Absolute, out var action) || action.Scheme != configured.Scheme
            || action.Host != configured.Host || action.Port != configured.Port || action.UserInfo.Length != 0)
            throw new ArgumentException("Action URL must use the configured public origin.", nameof(actionUrl));
        return action.PathAndQuery.TrimStart('/') + action.Fragment;
    }
}
