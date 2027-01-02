using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;

/// <summary>La parte de los avisos con título, párrafos y datos, y la cabecera de una organización con su logo.</summary>
internal sealed partial class EmailTemplateRenderer
{
    private const string ActionStyle = "display:inline-block;padding:10px 20px;border-radius:8px;background-color:#366d2a;"
        + "background-color:oklch(0.5 0.1 195);color:#fff;font-weight:bold;text-decoration:none;";
    private const string LogoStart = "<!--logo-->";
    private const string LogoEnd = "<!--/logo-->";
    private const string LogoContentId = "organization-logo";
    private const string CardStyle = "max-width:560px;";
    private const int LogoMaxWidth = 200;
    private const int LogoMaxHeight = 40;

    /// <summary>
    /// Tablero Mensajes: el título, los párrafos, la grilla de datos, el botón, las notas y, en el pie, el del aviso arriba
    /// del de todos los correos. Los textos llegan traducidos y formateados: acá solo se escapan y se ubican.
    /// </summary>
    public async Task<EmailMessage> RenderNoticeAsync(string to, EmailNotice notice, CultureProfile culture,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var branding = await BrandingAsync(cancellationToken);
        var layoutFooter = NotificationTexts.Format("Layout.Footer", culture, branding.AppName);
        var content = Fill("Notice.html", new Dictionary<string, string>
        {
            ["Title"] = Encode(notice.Title),
            ["Paragraphs"] = string.Concat(notice.Paragraphs.Select(value => $"<p style=\"margin:0 0 16px;\">{Encode(value)}</p>")),
            ["Details"] = notice.Details.Count == 0 ? string.Empty
                : "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" "
                    + "style=\"margin:0 0 20px;padding:10px 0;border:1px solid #e5e7eb;border-radius:8px;\">"
                    + string.Concat(notice.Details.Select(detail =>
                        $"<tr><td style=\"padding:6px 16px;width:110px;color:#6b7280;\">{Encode(detail.Label)}</td><td style=\"padding:6px 16px;color:#111827;\">{Encode(detail.Value)}</td></tr>"))
                    + "</table>",
            ["Action"] = notice.Action is not { } action ? string.Empty
                : $"<p style=\"margin:0 0 20px;\"><a href=\"{Encode(action.Url)}\" style=\"{ActionStyle}\">{Encode(action.Label)}</a></p>",
            ["Note"] = string.Concat(notice.Notes.Select(note => $"<p style=\"margin:0 0 8px;color:#6b7280;font-size:14px;\">{Encode(note)}</p>")),
        });
        var html = Fill(LayoutTemplate, new Dictionary<string, string>
        {
            ["Lang"] = Encode(culture.Entry.LanguageCode),
            ["Title"] = Encode(notice.Title),
            ["Header"] = notice.Header is { } header ? LogoStart + Encode(header.Name) + LogoEnd : HeaderHtml(branding),
            ["Content"] = content,
            ["Footer"] = notice.Footer is { Length: > 0 } footer ? Encode(footer) + "<br>" + Encode(layoutFooter) : Encode(layoutFooter),
        });
        if (notice.Header?.Color is { } color)
            html = html.Replace(CardStyle, CardStyle + "border-top:4px solid " + Encode(color) + ";", StringComparison.Ordinal);
        var text = new List<string> { notice.Title };
        text.AddRange(notice.Paragraphs);
        text.AddRange(notice.Details.Select(detail => detail.Label + ": " + detail.Value));
        if (notice.Action is { } link) text.Add(link.Label + ": " + link.Url);
        text.AddRange(notice.Notes);
        if (notice.Footer is { Length: > 0 } own) text.Add(own);
        text.Add(layoutFooter);
        return new EmailMessage(to, notice.Subject, html, string.Join(Environment.NewLine + Environment.NewLine, text))
        {
            OrganizationLogo = notice.Header is { HasLogo: true },
        };
    }

    /// <summary>Cambia el nombre de la cabecera por el logo, hasta 200 × 40 y con su proporción. Sin logo queda el nombre.</summary>
    internal static EmailMessage WithOrganizationLogo(EmailMessage message, OrganizationLetterhead letterhead)
    {
        var start = message.HtmlBody.IndexOf(LogoStart, StringComparison.Ordinal);
        var end = message.HtmlBody.IndexOf(LogoEnd, StringComparison.Ordinal);
        if (letterhead.Logo is not { } logo || start < 0 || end < start) return message;

        var scale = logo is { Width: { } width, Height: { } height }
            ? Math.Min(1, Math.Min(LogoMaxWidth / (double)width, LogoMaxHeight / (double)height)) : 1;
        var size = logo is { Width: { } w, Height: { } h }
            ? string.Create(CultureInfo.InvariantCulture, $" width=\"{Math.Max(1, (int)(w * scale))}\" height=\"{Math.Max(1, (int)(h * scale))}\"")
            : string.Create(CultureInfo.InvariantCulture, $" height=\"{LogoMaxHeight}\"");
        var plate = logo.Plate is { } color ? $"background-color:{Encode(color)};padding:8px 12px;border-radius:6px;" : string.Empty;
        var name = logo.NeedsName ? $"<td style=\"padding-left:10px;font-size:16px;font-weight:bold;color:#111827;\">{Encode(letterhead.Name)}</td>" : string.Empty;
        var html = "<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr>"
            + $"<td style=\"{plate}\"><img src=\"cid:{LogoContentId}\" alt=\"{Encode(letterhead.Name)}\"{size} "
            + $"style=\"display:block;border:0;max-width:{LogoMaxWidth}px;max-height:{LogoMaxHeight}px;\"></td>{name}</tr></table>";
        return message with
        {
            HtmlBody = string.Concat(message.HtmlBody.AsSpan(0, start), html, message.HtmlBody.AsSpan(end + LogoEnd.Length)),
            InlineLogo = new EmailInlineImage(LogoContentId, logo.Content.Bytes, logo.Content.MediaType),
        };
    }
}
