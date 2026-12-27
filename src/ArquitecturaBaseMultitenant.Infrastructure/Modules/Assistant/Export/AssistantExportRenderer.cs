using System.Text;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Export;

/// <summary>
/// Escribe la conversación exportada. Tapa con su marca a quien borró su cuenta y a quien fue invitado y nunca tuvo una, y neutraliza los
/// enlaces, las imágenes y el HTML que hayan quedado en el texto.
/// </summary>
internal sealed class AssistantExportRenderer : IAssistantExportRenderer
{
    private const string DeletedGroup = "deleted";
    private const string InvitedGroup = "invited";
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    public AssistantFileResponse Render(AssistantConversationSummaryResponse conversation, IReadOnlyList<AssistantMessageResponse> messages,
        AssistantExportFormat format, AssistantExportRedaction? redaction = null, IReadOnlyDictionary<string, string>? screenNames = null)
    {
        var notice = conversation.HasDeletedAccount ? AssistantTexts.Get("Export.DeletedAccountNotice") : null;
        var pattern = BuildRedactionPattern(redaction);
        var title = conversation.Title is { } rawTitle ? rawTitle : AssistantTexts.Get("Export.Title");
        var sanitizedPlainTitle = conversation.Title is not null ? Anonymize(title, pattern, escapeMarkdown: false, inline: false) : title;
        if (format == AssistantExportFormat.Markdown)
        {
            var text = new StringBuilder().Append("# ").AppendLine(Anonymize(title, pattern, escapeMarkdown: true, inline: true)).AppendLine();
            if (notice is not null) text.Append("> ").AppendLine(notice).AppendLine();
            foreach (var message in messages)
            {
                text.Append("## ").AppendLine(Role(message.Role)).AppendLine();
                if (FromScreenLine(message, screenNames) is { } fromScreen)
                    text.Append('_').Append(EscapeMarkdown(fromScreen)).AppendLine("_").AppendLine();
                text.AppendLine(Anonymize(message.Text, pattern, escapeMarkdown: true, inline: false)).AppendLine();
                foreach (var attachment in message.Attachments) text.Append("- ").AppendLine(Anonymize(attachment.FileName, pattern, escapeMarkdown: true, inline: true));
            }
            return new AssistantFileResponse(new MemoryStream(Encoding.UTF8.GetBytes(text.ToString()), writable: false), "text/markdown; charset=utf-8", "conversation.md");
        }
        var (document, section) = PdfRenderer.CreateA4Document(sanitizedPlainTitle);
        section.PageSetup.TopMargin = Unit.FromCentimeter(2);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(2);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(2);
        section.PageSetup.RightMargin = Unit.FromCentimeter(2);
        section.AddParagraph(sanitizedPlainTitle, StyleNames.Heading1);
        if (notice is not null)
        {
            var banner = section.AddParagraph(notice);
            banner.Format.Font.Italic = true;
            banner.Format.SpaceAfter = Unit.FromPoint(10);
        }
        foreach (var message in messages)
        {
            section.AddParagraph(Role(message.Role), StyleNames.Heading2);
            if (FromScreenLine(message, screenNames) is { } fromScreen)
            {
                var origin = section.AddParagraph(fromScreen);
                origin.Format.Font.Italic = true;
            }
            // Plain text only: no HTML/Markdown interpreter, downloads or attachment originals.
            var body = Anonymize(message.Text, pattern, escapeMarkdown: false, inline: false);
            foreach (var line in body.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n')) section.AddParagraph(line);
            foreach (var attachment in message.Attachments)
                section.AddParagraph(Anonymize(attachment.FileName, pattern, escapeMarkdown: false, inline: false));
        }
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Alignment = ParagraphAlignment.Center;
        footer.AddPageField();
        return new AssistantFileResponse(PdfRenderer.Render(document), "application/pdf", "conversation.pdf");
    }

    /// <summary>
    /// Un solo patrón para los dos grupos, del texto más largo al más corto: por separado, el nombre corto de uno taparía la mitad del largo del
    /// otro y dejaría el resto a la vista. El mismo texto en los dos lleva la marca de la baja.
    /// </summary>
    private static Regex? BuildRedactionPattern(AssistantExportRedaction? redaction)
    {
        if (redaction is null) return null;
        var terms = redaction.DeletedAccounts.Select(label => (Label: label.Trim(), Group: DeletedGroup))
            .Concat(redaction.InvitedPeople.Select(label => (Label: label.Trim(), Group: InvitedGroup)))
            .Where(term => term.Label.Length >= 2)
            .DistinctBy(term => term.Label, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(term => term.Label.Length)
            .ThenBy(term => term.Label, StringComparer.Ordinal)
            .Select(term =>
            {
                var prefix = char.IsLetterOrDigit(term.Label[0]) ? @"(?<![\p{L}\p{N}])" : string.Empty;
                var suffix = char.IsLetterOrDigit(term.Label[^1]) ? @"(?![\p{L}\p{N}])" : string.Empty;
                return $"{prefix}(?<{term.Group}>{Regex.Escape(term.Label)}){suffix}";
            })
            .ToArray();
        return terms.Length == 0 ? null : new Regex(string.Join('|', terms), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
    }

    private static string Marker(Match match) =>
        AssistantTexts.Get(match.Groups[InvitedGroup].Success ? "Export.InvitedPersonMarker" : "Export.DeletedAccountMarker");

    private static string Anonymize(string value, Regex? pattern, bool escapeMarkdown, bool inline)
    {
        var normalized = inline ? value.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal) : value;
        if (pattern is null) return escapeMarkdown ? EscapeMarkdown(normalized) : normalized;
        var builder = new StringBuilder(normalized.Length + 16);
        var last = 0;
        foreach (Match match in pattern.Matches(normalized))
        {
            if (match.Index > last)
            {
                var plain = normalized[last..match.Index];
                builder.Append(escapeMarkdown ? EscapeMarkdown(plain) : plain);
            }
            builder.Append(Marker(match));
            last = match.Index + match.Length;
        }
        if (last < normalized.Length)
        {
            var tail = normalized[last..];
            builder.Append(escapeMarkdown ? EscapeMarkdown(tail) : tail);
        }
        return builder.ToString();
    }

    private static string? FromScreenLine(AssistantMessageResponse message, IReadOnlyDictionary<string, string>? screenNames)
    {
        if (message.Role != AssistantMessageRole.User || message.Context is not { Screen: { } screen }) return null;
        var label = screenNames is not null && screenNames.TryGetValue(screen, out var display) && !string.IsNullOrWhiteSpace(display)
            ? display : screen;
        return AssistantTexts.Get("Export.FromScreen").Replace("{0}", label, StringComparison.Ordinal);
    }

    private static string Role(AssistantMessageRole role) => AssistantTexts.Get(role == AssistantMessageRole.User ? "Export.User" : "Export.Assistant");

    /// <summary>Neutraliza sintaxis Markdown y HTML activa (links, imágenes, backticks y etiquetas) preservando saltos de línea.</summary>
    private static string EscapeMarkdown(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("!", "\\!", StringComparison.Ordinal)
        .Replace("[", "\\[", StringComparison.Ordinal)
        .Replace("]", "\\]", StringComparison.Ordinal)
        .Replace("(", "\\(", StringComparison.Ordinal)
        .Replace(")", "\\)", StringComparison.Ordinal)
        .Replace("`", "\\`", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
