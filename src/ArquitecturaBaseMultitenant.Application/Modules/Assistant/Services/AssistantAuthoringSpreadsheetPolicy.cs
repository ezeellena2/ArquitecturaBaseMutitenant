using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal static class AssistantAuthoringSpreadsheetPolicy
{
    internal static string? SafeFileName(string mediaType) => mediaType switch
    {
        FileMediaTypes.ExcelOpenXml => "assistant.xlsx",
        FileMediaTypes.Csv => "assistant.csv",
        _ => null,
    };

    internal static JsonElement MarkImportSource(JsonElement content)
    {
        if (JsonNode.Parse(content.GetRawText()) is not JsonObject document)
            throw new InvalidOperationException("An authoring catalog proposal needs structured content.");
        document["hasImportSource"] = true;
        return JsonSerializer.SerializeToElement(document);
    }
}
