using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDocumentReplyTextBuilder(ITenantSettingsReader settings, DisplayFormatter format)
{
    internal async Task<string?> BuildAsync(StructuredDocumentMessage message, string culture, CancellationToken ct)
    {
        var key = $"Document.{message.Kind}";
        var template = WhatsAppTexts.Get(key, culture);
        if (message.DateUtc is { } date)
        {
            if (await settings.FindCurrentAsync(ct) is not { } organization) return null;
            var context = await format.CreateAsync(culture, organization.DefaultTimeZoneId, ct);
            var day = format.FormatDate(date, context);
            return message.Label is { } number ? DisplayFormatter.FormatResource(template, context.Profile, number, day)
                : DisplayFormatter.FormatResource(template, context.Profile, day);
        }
        return message.Count is { } count
            ? DisplayFormatter.FormatResource(template, CultureInfo.GetCultureInfo(culture), count, message.Label ?? string.Empty)
            : template;
    }
}
