using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppAuthoringSummaryBuilder
{
    private const int MaxShownQuestions = 10;

    internal static string? Build(StructuredAuthoringProposal proposal, CultureProfile culture)
    {
        var content = proposal.Content;
        if (ReadText(content, "name") is not { } name) return null;
        return proposal.Kind switch
        {
            StructuredAuthoringKind.Form => FormSummary(content, name, culture),
            StructuredAuthoringKind.Catalog => CatalogSummary(content, name, culture),
            _ => null,
        };
    }

    internal static string? CatalogImportReview(StructuredAuthoringProposal proposal, CultureProfile culture, string url) =>
        ReadText(proposal.Content, "name") is { } name ? WhatsAppTexts.Format("Authoring.ReviewImport", culture, name, url) : null;

    private static string? FormSummary(JsonElement content, string name, CultureProfile culture)
    {
        if (ReadText(content, "prefix") is not { } prefix ||
            !content.TryGetProperty("questions", out var questions) || questions.ValueKind != JsonValueKind.Array)
            return null;

        var total = questions.GetArrayLength();
        var lines = new List<string>(MaxShownQuestions + 2)
        {
            WhatsAppTexts.Format("Authoring.FormSummary", culture, name, prefix),
        };
        var remainingLength = WhatsAppTextLimits.BotText - lines[0].Length - 70;
        var included = 0;
        foreach (var question in questions.EnumerateArray().Take(MaxShownQuestions))
        {
            var label = ReadText(question, "label");
            if (label is null) break;
            var type = ReadText(question, "type");
            var typeLabel = type is null ? null : WhatsAppTexts.ResourceManager.GetString($"Authoring.FieldType.{type}", culture.Culture);
            var display = typeLabel is null ? label : WhatsAppTexts.Format("Authoring.FieldLine", culture, label, typeLabel);
            if (display.Length + 1 > remainingLength) break;
            lines.Add(display);
            remainingLength -= display.Length + 1;
            included++;
        }
        if (included < total) lines.Add(WhatsAppTexts.Format("Authoring.MoreQuestions", culture, total - included));
        return TextNormalizer.Truncate(string.Join('\n', lines), WhatsAppTextLimits.BotText);
    }

    private static string CatalogSummary(JsonElement content, string name, CultureProfile culture)
    {
        var fields = content.TryGetProperty("fields", out var values) && values.ValueKind == JsonValueKind.Array
            ? values.GetArrayLength() : 0;
        var rows = content.TryGetProperty("total", out var total) && total.TryGetInt32(out var count) ? count : 0;
        return WhatsAppTexts.Format("Authoring.CatalogSummary", culture, name, fields, rows);
    }

    private static string? ReadText(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
}
