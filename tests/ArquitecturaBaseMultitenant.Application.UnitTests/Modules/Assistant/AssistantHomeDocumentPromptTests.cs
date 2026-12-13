using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantHomeDocumentPromptTests
{
    [Fact]
    public void Word_sends_extracted_text_and_published_template_refs_as_data_only()
    {
        var request = new ChatMessage(ChatRole.User, "Armá un formulario");
        var system = new ChatMessage(ChatRole.System, "Trabajá con las herramientas disponibles");
        var template = new StructuredDocumentTemplate(Guid.NewGuid(), "Remito de entrega", null);
        var example = new AssistantPreparedAuthoringExample(new AssistantAttachmentContent(Guid.NewGuid(), FileMediaTypes.WordOpenXml, [1, 2]),
            new StructuredAuthoringPreparedExample("Documento ficticio", [template]));

        AssistantHomeDocumentPrompt.Add(request, system, example, "es-AR");

        Assert.DoesNotContain(request.Contents, item => item is DataContent);
        Assert.Contains(request.Contents.OfType<TextContent>(), item => item.Text.Contains("Documento ficticio", StringComparison.Ordinal));
        Assert.Contains(request.Contents.OfType<TextContent>(), item => item.Text.Contains(template.Id.ToString("D"), StringComparison.Ordinal));
        Assert.DoesNotContain("Documento ficticio", system.Text ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(template.Id.ToString("D"), system.Text ?? string.Empty, StringComparison.Ordinal);
    }
}
