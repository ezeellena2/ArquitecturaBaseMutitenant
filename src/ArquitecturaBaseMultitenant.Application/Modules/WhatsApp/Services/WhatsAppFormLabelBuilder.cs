using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Arma el texto visible de una oferta y las opciones del documento sin cambiar la versión ni la respuesta elegida.</summary>
internal static class WhatsAppFormLabelBuilder
{
    internal static string Message(string culture, string name, string? icon, bool assistant, string? explanation = null)
    {
        var template = assistant ? WhatsAppTexts.Get("Flow.AssistantOffer", culture) : WhatsAppTexts.Get("Flow.DefaultMessage", culture);
        return Render(name, icon, label => DisplayFormatter.FormatResource(template, CultureInfo.GetCultureInfo(culture), label), explanation);
    }

    internal static string Spreadsheet(string culture, StructuredDocumentBatchRow row, string label, string? icon, string? explanation)
    {
        var template = WhatsAppTexts.Get("Flow.DocumentSpreadsheetOffer", culture);
        return Render(label, icon, text => DisplayFormatter.FormatResource(template, CultureInfo.GetCultureInfo(culture),
            row.Position, row.Count, text), explanation);
    }

    internal static string Prefill(string culture, string fields, string name, string? icon)
    {
        var template = WhatsAppTexts.Get("Flow.ChatPrefillOffer", culture);
        return Render(name, icon, label => DisplayFormatter.FormatResource(template, CultureInfo.GetCultureInfo(culture),
            fields, Message(culture, label, null, assistant: true)), null);
    }

    // El texto propio y la explicación que ya cabía tienen prioridad sobre el adorno.
    private static string Render(string name, string? icon, Func<string, string> format, string? explanation)
    {
        var body = format(name);
        var remaining = WhatsAppTextLimits.FlowMessageBody - body.Length - 1;
        var suffix = remaining > 0 && WhatsAppReplyPolicy.Check(explanation, remaining) is { IsSuccess: true } valid
            ? "\n" + valid.Value : string.Empty;
        if (icon is { Length: > 0 })
        {
            var decorated = format($"{icon} {name}");
            if (decorated.Length + suffix.Length <= WhatsAppTextLimits.FlowMessageBody) return decorated + suffix;
        }
        return TextNormalizer.Truncate(body, WhatsAppTextLimits.FlowMessageBody)! + suffix;
    }

    internal static WhatsAppReplyButton[]? Options(StructuredDocumentMessage message, bool list, string culture)
    {
        if (message.Choices is not { Count: > 0 } choices) return null;
        var limit = list ? WhatsAppOutboundMessage.MaxListRowTitle : WhatsAppOutboundMessage.MaxListButton;
        var icons = message.ChoiceIcons?.Count == choices.Count ? message.ChoiceIcons : null;
        return [.. choices.Select((label, index) => new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(message.DocumentId, index + 1),
            Title(label, icons?[index], limit))),
            new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(message.DocumentId, 0), WhatsAppTexts.Get("Document.Other", culture))];
    }

    private static string Title(string name, string? icon, int limit)
    {
        if (icon is { Length: > 0 } && icon.Length + 1 + name.Length <= limit) return $"{icon} {name}";
        if (name.Length <= limit) return name;

        // El canal ya abrevia un nombre largo. Conservar únicamente grafemas enteros.
        var end = 0;
        while (end < name.Length)
        {
            var next = end + StringInfo.GetNextTextElementLength(name.AsSpan(end));
            if (next > limit) break;
            end = next;
        }
        return end == 0 ? "…" : name[..end];
    }
}
