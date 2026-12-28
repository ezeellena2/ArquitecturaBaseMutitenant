using System.Globalization;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Suma al pedido el documento de ejemplo con el que se arma un formulario y las plantillas publicadas que se le parecen.</summary>
internal static class AssistantHomeDocumentPrompt
{
    internal static void Add(ChatMessage request, ChatMessage system, AssistantPreparedAuthoringExample example, string? culture)
    {
        var language = culture is null ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        var instructions = Resources.AssistantTexts.ResourceManager.GetString("Runtime.HomeDocumentAuthoring", language)
            ?? throw new InvalidOperationException("The authoring document prompt is missing.");
        system.Contents.Add(new TextContent(instructions));
        if (example.Prepared.Text is { } text)
            request.Contents.Add(new TextContent(Models.AssistantProviderJson.Serialize(new { kind = "documentText", text })));
        else
            request.Contents.Add(new DataContent(example.File.Bytes, example.File.MediaType));
        if (example.Prepared.Templates.Count > 0)
            request.Contents.Add(new TextContent(Models.AssistantProviderJson.Serialize(new { kind = "publishedTemplates", templates = example.Prepared.Templates })));
    }
}
