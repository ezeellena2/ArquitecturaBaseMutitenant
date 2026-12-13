using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppChatPrefillPolicy
{
    internal static IReadOnlyList<StructuredCapturedValue> ReadIncoming(StructuredFormVersion version,
        IReadOnlySet<Guid> alreadyFilled, WhatsAppSharedLocation? location, WhatsAppSharedContact? contact)
    {
        var added = new List<StructuredCapturedValue>();
        foreach (var (field, source) in version.ChatPrefillFields)
        {
            if (alreadyFilled.Contains(field)) continue;
            var text = source switch
            {
                StructuredChatPrefillData.LocationAddress => location?.Address,
                StructuredChatPrefillData.ContactName => contact?.Name,
                StructuredChatPrefillData.ContactPhone => contact?.Phone,
                _ => null,
            };
            if (text is not null) added.Add(new StructuredCapturedValue(field, Text: text));
        }
        return added;
    }

    internal static IReadOnlyList<StructuredCapturedValue>? Restore(StructuredFormVersion version,
        IReadOnlyList<WhatsAppStoredPrefillValue> stored)
    {
        if (stored.Count == 0) return [];
        var questions = version.Questions.ToDictionary(question => question.FieldId);
        var values = new List<StructuredCapturedValue>(stored.Count);
        foreach (var value in stored)
        {
            if (!questions.TryGetValue(value.FieldId, out var question) || Restore(question, value) is not { } decoded)
                return null;
            values.Add(decoded);
        }
        return values;
    }

    private static StructuredCapturedValue? Restore(StructuredFormQuestion question, WhatsAppStoredPrefillValue value) => question.Type switch
    {
        StructuredQuestionType.ShortText or StructuredQuestionType.LongText => new(value.FieldId, Text: value.Value),
        StructuredQuestionType.Number when decimal.TryParse(value.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var number) => new(value.FieldId, Number: number),
        StructuredQuestionType.Date when DateOnly.TryParseExact(value.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) => new(value.FieldId, Date: date),
        StructuredQuestionType.YesNo when bool.TryParse(value.Value, out var yes) => new(value.FieldId, Bool: yes),
        StructuredQuestionType.Choice when value.ItemId is { } item => new(value.FieldId,
            Choices: [new(item, value.Value, question.CatalogId)]),
        _ => null,
    };
}
