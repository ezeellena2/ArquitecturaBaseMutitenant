using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppFlowBuilder
{
    internal static void SetRetainedDocumentData(JsonObject data, StructuredDocumentAttachment? attachment, string culture)
    {
        var title = WhatsAppTexts.Get("Flow.RetainedDocument.Title", culture);
        data[DocumentPickerVisible] = attachment is null;
        data[DocumentRetainedVisible] = attachment is not null;
        data[DocumentRetainedTitle] = title;
        data[DocumentRetainedName] = attachment is null ? title : DisplayFormatter.FormatResource(
            WhatsAppTexts.Get("Flow.RetainedDocument.Name", culture), CultureInfo.GetCultureInfo(culture), attachment.FileName);
    }
}
