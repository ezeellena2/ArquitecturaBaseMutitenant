using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;

/// <summary>
/// Combina plantillas HTML embebidas con textos localizados para producir correos de ingreso y avisos. Escapa los valores
/// variables antes de insertarlos en el HTML. El nombre de la aplicación y el logo son los de «Nombre y correos» de
/// Plataforma (273), leídos para cada correo; sin lector (los tests de plantillas), los de las opciones de correo.
/// </summary>
internal sealed partial class EmailTemplateRenderer(IOptions<EmailOptions> options, DisplayFormatter? formatter = null,
    IPlatformSettingsReader? settings = null) : IEmailTemplateRenderer
{
    private readonly DisplayFormatter? _formatter = formatter;
    private const string LayoutTemplate = "_Layout.html";
    private const string LoginCodeTemplate = "LoginCode.html";
    private const string SignupCodeTemplate = "SignupCode.html";
    private static readonly ConcurrentDictionary<string, string> Templates = new(StringComparer.Ordinal);

    public async Task<EmailMessage> RenderLoginCodeAsync(string to, string code, int lifetimeMinutes, CultureProfile culture,
        CancellationToken cancellationToken) =>
        RenderCode(await BrandingAsync(cancellationToken), LoginCodeTemplate, to, code, lifetimeMinutes, culture);

    public async Task<EmailMessage> RenderSignupCodeAsync(string to, string code, int lifetimeMinutes, CultureProfile culture,
        CancellationToken cancellationToken) =>
        RenderCode(await BrandingAsync(cancellationToken), SignupCodeTemplate, to, code, lifetimeMinutes, culture);

    public async Task<EmailMessage> RenderVerifyEmailCodeAsync(string to, string code, int lifetimeMinutes,
        CultureProfile culture, CancellationToken cancellationToken) =>
        RenderCode(await BrandingAsync(cancellationToken), LoginCodeTemplate, to, code, lifetimeMinutes, culture, "VerifyEmail");

    private async Task<PlatformBrandingRow> BrandingAsync(CancellationToken cancellationToken) => settings is null
        ? new PlatformBrandingRow(options.Value.AppName, options.Value.AppName,
            string.IsNullOrWhiteSpace(options.Value.LogoUrl) ? null : options.Value.LogoUrl)
        : await settings.FindBrandingAsync(cancellationToken);

    public async Task<EmailMessage> RenderAccountNoticeAsync(string to, AccountNotice notice, CultureProfile culture,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var branding = notice is AccountNotice.ModuleRequestDecided decision ? decision.Branding : await BrandingAsync(cancellationToken);
        if (notice is AccountNotice.OperatorInvited operatorInvited)
            return await RenderOperatorInvitedAsync(branding, to, operatorInvited, culture, cancellationToken);
        var greeting = string.IsNullOrWhiteSpace(notice.RecipientName)
            ? NotificationTexts.Get("Greeting.Unnamed", culture)
            : NotificationTexts.Format("Greeting.Named", culture, notice.RecipientName);

        var appName = branding.AppName;
        var (key, template, paragraphs, actionLabel, actionUrl, note) =
            await NoticeContentAsync(notice, greeting, appName, culture, cancellationToken);
        var title = NotificationTexts.Get(key + ".Title", culture);
        var subject = NotificationTexts.Get(key + ".Subject", culture);
        var htmlContent = Fill(template, new Dictionary<string, string>
        {
            ["Title"] = Encode(title),
            ["Paragraphs"] = string.Join(string.Empty, paragraphs.Select(value => $"<p style=\"margin:0 0 16px;\">{Encode(value)}</p>")),
            ["Action"] = actionLabel.Length == 0 ? string.Empty :
                $"<p style=\"margin:0 0 20px;\"><a href=\"{Encode(actionUrl)}\" style=\"{ActionStyle}\">{Encode(actionLabel)}</a></p>",
            ["Note"] = note.Length == 0 ? string.Empty : $"<p style=\"margin:0;color:#6b7280;font-size:14px;\">{Encode(note)}</p>",
        });
        var html = Fill(LayoutTemplate, new Dictionary<string, string>
        {
            ["Lang"] = Encode(culture.Entry.LanguageCode),
            ["Title"] = Encode(title),
            ["Header"] = HeaderHtml(branding),
            ["Content"] = htmlContent,
            ["Footer"] = Encode(NotificationTexts.Format("Layout.Footer", culture, appName)),
        });
        var textParts = new List<string> { title };
        textParts.AddRange(paragraphs);
        if (actionLabel.Length > 0) textParts.Add($"{actionLabel}: {actionUrl}");
        if (note.Length > 0) textParts.Add(note);
        textParts.Add(NotificationTexts.Format("Layout.Footer", culture, appName));
        return new EmailMessage(to, subject, html, string.Join(Environment.NewLine + Environment.NewLine, textParts));
    }

    private async Task<(string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)>
        NoticeContentAsync(AccountNotice notice, string greeting, string appName, CultureProfile culture, CancellationToken cancellationToken) =>
        notice switch
        {
            AccountNotice.DataExportReady ready => await DataExportReadyAsync(ready, greeting, appName, culture, cancellationToken),
            AccountNotice.LoginMethodChanged changed => await MethodChangedAsync(changed, greeting, appName, culture, cancellationToken),
            AccountNotice.ReviewLoginMethods review => (
                "ReviewLoginMethods", "AccountDeletionCancelled.html",
                [NotificationTexts.Format("ReviewLoginMethods.Body", culture, greeting, review.OrganizationName, appName),
                    NotificationTexts.Format("ReviewLoginMethods.ManagedEmail", culture, review.OrganizationName)],
                NotificationTexts.Get("ReviewLoginMethods.Action", culture), review.ActionUrl, string.Empty),
            AccountNotice.DeletionRequested requested => await DeletionRequestedAsync(requested, greeting, appName, culture, cancellationToken),
            AccountNotice.DeletionCancelled cancelled => await DeletionCancelledAsync(cancelled, greeting, appName, culture, cancellationToken),
            AccountNotice.AccountDeleted => ("AccountDeleted", "AccountDeleted.html",
                new[] { NotificationTexts.Format("AccountDeleted.Body", culture, greeting, appName),
                    NotificationTexts.Get("AccountDeleted.After", culture) }, string.Empty, string.Empty, string.Empty),
            AccountNotice.OrganizationRejected rejected => ("OrganizationRejected", "AccountDeleted.html",
                new[] { NotificationTexts.Format("OrganizationRejected.Body", culture, greeting, rejected.OrganizationName) },
                string.Empty, string.Empty, NotificationTexts.Get("OrganizationRejected.PersonalUnaffected", culture)),
            AccountNotice.ModuleRequestDecided module => ModuleDecision(module, greeting, culture),
            AccountNotice.OrganizationApproved approved => ("OrganizationApproved", "AccountDeleted.html",
                new[] { NotificationTexts.Format("OrganizationApproved.Body", culture, greeting, approved.OrganizationName) },
                string.Empty, string.Empty, NotificationTexts.Get("OrganizationApproved.Note", culture)),
            AccountNotice.PublicPageModerated moderated => ("PublicPageModeration", "AccountDeleted.html",
                new[] { NotificationTexts.Format(moderated.IsBlocked ? "PublicPageModeration.BlockedBody" : "PublicPageModeration.AllowedBody",
                    culture, greeting, moderated.OrganizationName) },
                string.Empty, string.Empty, NotificationTexts.Get("PublicPageModeration.Note", culture)),
            AccountNotice.RecoveryReceived => ("RecoveryReceived", "AccountDeleted.html",
                new[] { NotificationTexts.Format("RecoveryReceived.Body", culture, appName) },
                string.Empty, string.Empty, NotificationTexts.Get("RecoveryReceived.Note", culture)),
            AccountNotice.RecoveryRequested requested => await RecoveryRequestedAsync(requested, greeting, appName,
                culture, cancellationToken),
            AccountNotice.RecoveryApproved approved => ("RecoveryApproved", "AccountDeletionCancelled.html",
                new[] { NotificationTexts.Format("RecoveryApproved.Body", culture, appName) },
                NotificationTexts.Get("Action.Login", culture), approved.ActionUrl,
                NotificationTexts.Get("RecoveryApproved.Note", culture)),
            AccountNotice.RecoveryRejected => ("RecoveryRejected", "AccountDeleted.html",
                new[] { NotificationTexts.Get("RecoveryRejected.Body", culture),
                    NotificationTexts.Get("RecoveryRejected.Again", culture) },
                string.Empty, string.Empty, string.Empty),
            _ => throw new NotSupportedException("This account notice template belongs to a later stage."),
        };

    private static (string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)
        ModuleDecision(AccountNotice.ModuleRequestDecided module, string greeting, CultureProfile culture)
    {
        var key = module.Approved ? "ModuleApproved" : "ModuleRejected";
        var detail = module.Approved ? module.LastDay is { } day
            ? NotificationTexts.Format(module.WasOn ? "ModuleApproved.Extended" : "ModuleApproved.Until", culture, day)
            : NotificationTexts.Get("ModuleApproved.NoEnd", culture)
            : NotificationTexts.Format("ModuleRejected.Reason", culture, module.PublicReason ?? string.Empty);
        return (key, "AccountDeleted.html",
            [NotificationTexts.Format(key + ".Body", culture, greeting, module.ModuleName, module.OrganizationName), detail],
            string.Empty, string.Empty, NotificationTexts.Get("ModuleRequest.Note", culture));
    }

    private async Task<(string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)>
        DataExportReadyAsync(AccountNotice.DataExportReady notice, string greeting, string appName,
            CultureProfile culture, CancellationToken ct)
    {
        var formatter = _formatter ?? throw new InvalidOperationException("DisplayFormatter is required for account notices.");
        var context = await formatter.CreateAsync(culture.Entry.Code, notice.TimeZoneId, ct);
        var deadline = formatter.FormatInstant(notice.ExpiresAtUtc, context);
        return ("DataExportReady", "AccountDeletionCancelled.html",
            [NotificationTexts.Format("DataExportReady.Body", culture, greeting, appName),
                NotificationTexts.Format("DataExportReady.Expiry", culture, deadline)],
            NotificationTexts.Get("DataExportReady.Action", culture), notice.ActionUrl,
            NotificationTexts.Get("Notice.NotMe", culture));
    }

    /// <summary>Lienzo v89: fecha y hora del pedido en la zona de la cuenta, sin botón y sin el método nuevo.</summary>
    private async Task<(string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)>
        RecoveryRequestedAsync(AccountNotice.RecoveryRequested notice, string greeting, string appName,
            CultureProfile culture, CancellationToken ct)
    {
        var formatter = _formatter ?? throw new InvalidOperationException("DisplayFormatter is required for account notices.");
        var context = await formatter.CreateAsync(culture.Entry.Code, notice.TimeZoneId, ct);
        return ("RecoveryRequested", "AccountDeleted.html",
            [NotificationTexts.Format("RecoveryRequested.Body", culture, greeting,
                    formatter.FormatDate(notice.RequestedAtUtc, context),
                    formatter.FormatTime(notice.RequestedAtUtc, context), appName),
                NotificationTexts.Get("RecoveryRequested.After", culture)],
            string.Empty, string.Empty, notice.SupportEmail is { } support
                ? NotificationTexts.Format("RecoveryRequested.NoteSupport", culture, support.Value)
                : string.Empty);
    }

    private async Task<(string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)>
        MethodChangedAsync(AccountNotice.LoginMethodChanged notice, string name, string appName,
            CultureProfile culture, CancellationToken ct)
    {
        var formatter = _formatter ?? throw new InvalidOperationException("DisplayFormatter is required for account notices.");
        var context = await formatter.CreateAsync(culture.Entry.Code, notice.TimeZoneId, ct);
        var date = formatter.FormatDate(notice.OccurredAtUtc, context);
        var time = formatter.FormatTime(notice.OccurredAtUtc, context);
        var key = (notice.Change, notice.MethodType) switch
        {
            (LoginMethodChange.Added, LoginMethodType.Phone) => "LoginMethodAddedPhone",
            (LoginMethodChange.Removed, LoginMethodType.Phone) => "LoginMethodRemovedPhone",
            (LoginMethodChange.Primary, LoginMethodType.Phone) => "LoginMethodPrimaryPhone",
            (LoginMethodChange.Added, LoginMethodType.Email) => "LoginMethodAddedEmail",
            (LoginMethodChange.Added, LoginMethodType.Google) => "LoginMethodAddedGoogle",
            (LoginMethodChange.Removed, LoginMethodType.Email) => "LoginMethodRemovedEmail",
            (LoginMethodChange.Removed, LoginMethodType.Google) => "LoginMethodRemovedGoogle",
            (LoginMethodChange.Primary, LoginMethodType.Email) => "LoginMethodPrimaryEmail",
            (LoginMethodChange.Primary, LoginMethodType.Google) => "LoginMethodPrimaryEmail",
            _ => throw new NotSupportedException("This login method notice has no approved copy."),
        };
        return (key, "LoginMethodChanged.html",
            [NotificationTexts.Format(key + ".Body", culture, name, date, time, notice.MaskedMethod, appName)],
            NotificationTexts.Get("Action.MyAccount", culture), notice.ActionUrl,
            NotificationTexts.Get("Notice.NotMe", culture));
    }

    private async Task<(string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)>
        DeletionRequestedAsync(AccountNotice.DeletionRequested notice, string name, string appName,
            CultureProfile culture, CancellationToken ct)
    {
        var formatter = _formatter ?? throw new InvalidOperationException("DisplayFormatter is required for account notices.");
        var context = await formatter.CreateAsync(culture.Entry.Code, notice.TimeZoneId, ct);
        var date = formatter.FormatDate(notice.RequestedAtUtc, context);
        var time = formatter.FormatTime(notice.RequestedAtUtc, context);
        var scheduled = formatter.FormatDate(notice.ScheduledForUtc, context);
        var key = notice.RequestedByPlatform ? "DeletionRequestedByPlatform" : "DeletionRequested";
        // Una cuenta suspendida ya tiene las sesiones cerradas y no puede entrar: sin «cerramos tus sesiones» ni botón.
        var body = notice.RequestedByPlatform && !notice.CanCancel ? key + ".BodySuspended" : key + ".Body";
        var note = !notice.RequestedByPlatform ? NotificationTexts.Get("DeletionRequested.Note", culture)
            : notice.CanCancel ? NotificationTexts.Get("DeletionRequestedByPlatform.Note", culture)
            : notice.SupportEmail is { } support
                ? NotificationTexts.Get("DeletionRequestedByPlatform.NoteSuspended", culture) + " "
                    + NotificationTexts.Format("DeletionRequestedByPlatform.SupportContact", culture, support.Value)
                : NotificationTexts.Get("DeletionRequestedByPlatform.NoteSuspended", culture);
        return (key, "AccountDeletionRequested.html",
            [NotificationTexts.Format(body, culture, name, date, time, appName),
                NotificationTexts.Format("DeletionRequested.Scheduled", culture, scheduled)],
            notice.CanCancel ? NotificationTexts.Get("Action.Login", culture) : string.Empty, notice.ActionUrl, note);
    }

    private async Task<(string Key, string Template, string[] Paragraphs, string Action, string Url, string Note)>
        DeletionCancelledAsync(AccountNotice.DeletionCancelled notice, string name, string appName,
            CultureProfile culture, CancellationToken ct)
    {
        var formatter = _formatter ?? throw new InvalidOperationException("DisplayFormatter is required for account notices.");
        var context = await formatter.CreateAsync(culture.Entry.Code, notice.TimeZoneId, ct);
        var date = formatter.FormatDate(notice.OccurredAtUtc, context);
        var time = formatter.FormatTime(notice.OccurredAtUtc, context);
        return ("DeletionCancelled", "AccountDeletionCancelled.html",
            [NotificationTexts.Format("DeletionCancelled.Body", culture, name, date, time, appName)],
            NotificationTexts.Get("Action.MyAccount", culture), notice.ActionUrl,
            NotificationTexts.Get("Notice.NotMe", culture));
    }

    private static EmailMessage RenderCode(PlatformBrandingRow branding, string template, string to, string code,
        int lifetimeMinutes, CultureProfile culture, string key = "LoginCode")
    {
        var appName = branding.AppName;
        var title = NotificationTexts.Get(key + ".Title", culture);
        var intro = NotificationTexts.Format(key + ".Intro", culture, appName);
        var expiry = NotificationTexts.Format(key + ".Expiry", culture, lifetimeMinutes);
        var footer = NotificationTexts.Format("Layout.Footer", culture, appName);

        var content = Fill(template, new Dictionary<string, string>
        {
            ["Title"] = Encode(title),
            ["Intro"] = Encode(intro),
            ["Code"] = Encode(code),
            ["Expiry"] = Encode(expiry),
        });
        var html = Fill(LayoutTemplate, new Dictionary<string, string>
        {
            ["Lang"] = Encode(culture.Entry.LanguageCode),
            ["Title"] = Encode(title),
            ["Header"] = HeaderHtml(branding),
            ["Content"] = content,
            ["Footer"] = Encode(footer),
        });
        var paragraphBreak = Environment.NewLine + Environment.NewLine;
        var text = string.Join(paragraphBreak, title, intro, code, expiry, footer);
        return new EmailMessage(to,
            NotificationTexts.Format(key + ".Subject", culture, code, appName), html, text);
    }

    private static string HeaderHtml(PlatformBrandingRow branding) => HeaderHtml(branding.AppName, branding.EmailLogoUrl);

    private static string HeaderHtml(string name, string? logoUrl) =>
        string.IsNullOrWhiteSpace(logoUrl)
            ? Encode(name)
            : $"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr><td style=\"padding-right:10px;\"><img src=\"{Encode(logoUrl)}\" alt=\"\" height=\"24\" width=\"24\" style=\"display:block;border:0;height:24px;width:24px;border-radius:7px;\"></td><td style=\"font-size:16px;font-weight:bold;color:#111827;\">{Encode(name)}</td></tr></table>";

    private static string Fill(string templateName, Dictionary<string, string> values) =>
        PlaceholderPattern().Replace(Load(templateName), match =>
            values.TryGetValue(match.Groups["name"].Value, out var value)
                ? value
                : throw new InvalidOperationException($"Template '{templateName}' has no value for '{match.Value}'."));

    private static string Load(string templateName) =>
        Templates.GetOrAdd(templateName, static name =>
        {
            using var stream = typeof(EmailTemplateRenderer).Assembly.GetManifestResourceStream("EmailTemplates." + name)
                ?? throw new InvalidOperationException($"Missing email template '{name}'.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    [GeneratedRegex(@"\{\{(?<name>[A-Za-z]+)\}\}")]
    private static partial Regex PlaceholderPattern();
}
