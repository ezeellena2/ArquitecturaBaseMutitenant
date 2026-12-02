using System.Text;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Export;

internal sealed class AssistantExportRenderer : IAssistantExportRenderer
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly object FontLock = new();

    public AssistantFileResponse Render(AssistantConversationSummaryResponse conversation, IReadOnlyList<AssistantMessageResponse> messages,
        AssistantExportFormat format, IReadOnlyList<string>? redactedLabels = null)
    {
        var marker = AssistantTexts.Get("Export.DeletedAccountMarker");
        var notice = conversation.HasDeletedAccount ? AssistantTexts.Get("Export.DeletedAccountNotice") : null;
        var pattern = BuildRedactionPattern(redactedLabels);
        var title = conversation.Title is { } rawTitle ? rawTitle : AssistantTexts.Get("Export.Title");
        var sanitizedPlainTitle = conversation.Title is not null ? Anonymize(title, pattern, marker, escapeMarkdown: false, inline: false) : title;
        if (format == AssistantExportFormat.Markdown)
        {
            var text = new StringBuilder().Append("# ").AppendLine(Anonymize(title, pattern, marker, escapeMarkdown: true, inline: true)).AppendLine();
            if (notice is not null) text.Append("> ").AppendLine(notice).AppendLine();
            foreach (var message in messages)
            {
                text.Append("## ").AppendLine(Role(message.Role)).AppendLine().AppendLine(Anonymize(message.Text, pattern, marker, escapeMarkdown: true, inline: false)).AppendLine();
                foreach (var attachment in message.Attachments) text.Append("- ").AppendLine(Anonymize(attachment.FileName, pattern, marker, escapeMarkdown: true, inline: true));
            }
            return new AssistantFileResponse(new MemoryStream(Encoding.UTF8.GetBytes(text.ToString()), writable: false), "text/markdown; charset=utf-8", "conversation.md");
        }
        lock (FontLock) GlobalFontSettings.FontResolver ??= new AssistantFontResolver();
        var document = new Document();
        document.Info.Title = sanitizedPlainTitle;
        document.Styles[StyleNames.Normal]!.Font.Name = "AssistantSans";
        document.Styles[StyleNames.Normal]!.Font.Size = 10;
        document.Styles[StyleNames.Normal]!.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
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
            // Plain text only: no HTML/Markdown interpreter, downloads or attachment originals.
            var body = Anonymize(message.Text, pattern, marker, escapeMarkdown: false, inline: false);
            foreach (var line in body.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n')) section.AddParagraph(line);
            foreach (var attachment in message.Attachments)
                section.AddParagraph(Anonymize(attachment.FileName, pattern, marker, escapeMarkdown: false, inline: false));
        }
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Alignment = ParagraphAlignment.Center;
        footer.AddPageField();
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        var output = new MemoryStream();
        renderer.PdfDocument.Save(output, closeStream: false);
        output.Position = 0;
        return new AssistantFileResponse(output, "application/pdf", "conversation.pdf");
    }

    private static Regex? BuildRedactionPattern(IReadOnlyList<string>? redactedLabels)
    {
        if (redactedLabels is null || redactedLabels.Count == 0) return null;
        var terms = redactedLabels
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Select(label => label.Trim())
            .Where(label => label.Length >= 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(label => label.Length)
            .ThenBy(label => label, StringComparer.Ordinal)
            .Select(label =>
            {
                var prefix = char.IsLetterOrDigit(label[0]) ? @"(?<![\p{L}\p{N}])" : string.Empty;
                var suffix = char.IsLetterOrDigit(label[^1]) ? @"(?![\p{L}\p{N}])" : string.Empty;
                return prefix + Regex.Escape(label) + suffix;
            })
            .ToArray();
        return terms.Length == 0 ? null : new Regex(string.Join('|', terms), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
    }

    private static string Anonymize(string value, Regex? pattern, string marker, bool escapeMarkdown, bool inline)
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
            builder.Append(marker);
            last = match.Index + match.Length;
        }
        if (last < normalized.Length)
        {
            var tail = normalized[last..];
            builder.Append(escapeMarkdown ? EscapeMarkdown(tail) : tail);
        }
        return builder.ToString();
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

internal sealed class AssistantFontResolver : IFontResolver
{
    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) => new("AssistantSans", bold, italic);
    public byte[]? GetFont(string faceName)
    {
        using var resource = typeof(AssistantFontResolver).Assembly.GetManifestResourceStream("AssistantExport.NotoSans.ttf")
            ?? throw new InvalidOperationException("The embedded export font is missing.");
        using var output = new MemoryStream();
        resource.CopyTo(output);
        return output.ToArray();
    }
}
