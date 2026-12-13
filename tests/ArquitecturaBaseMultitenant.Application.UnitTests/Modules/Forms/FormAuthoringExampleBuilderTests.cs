using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormAuthoringExampleBuilderTests
{
    [Fact]
    public async Task Reading_samples_bind_to_server_questions_and_an_unoffered_template_is_omitted()
    {
        var alias = Guid.NewGuid();
        var wrongType = Guid.NewGuid();
        var current = Guid.NewGuid();
        var original = new FormQuestionInput(null, FormQuestionType.ShortText, "Número de remito", null, true,
            null, null, null, null, null, null, null, ClientFieldId: alias);
        var number = original with { ClientFieldId = wrongType, Label = "Cantidad", Type = FormQuestionType.Number };
        var request = new CreateFormRequest("Remito", "REM", FormAudience.Employees, "Enviar", [original, number], []);
        var questions = new FormQuestionResponse[]
        {
            new(current, FormQuestionType.ShortText, "Número de remito", null, true, null, null, null, null, null, null, []),
            new(Guid.NewGuid(), FormQuestionType.Number, "Cantidad", null, true, null, null, null, null, null, null, []),
        };
        var reading = new FormReadingResponse("Un remito de entrega", true, [], [], null);
        var view = new FormAuthoringFormContent("Remito", "REM", "Enviar", FormAudience.Employees, questions, [], reading, null);
        var example = Guid.NewGuid();
        var source = new FormAuthoringExampleBuilder(null!, null!, new FormDocumentAuthoringLibraryResolver(null!));
        var draft = new StructuredAuthoringDraft(StructuredAuthoringKind.Form, FormAuthoringJson.Write(view), FormAuthoringJson.Write(request));
        var args = FormAuthoringJson.Write(new
        {
            similarTemplateId = Guid.NewGuid(),
            samples = new[]
            {
                new StructuredCapturedValue(alias, Text: "REM-4"),
                new StructuredCapturedValue(wrongType, Text: "dato de otro tipo"),
                new StructuredCapturedValue(Guid.NewGuid(), Text: "pregunta que no existe"),
            },
        });

        var result = await source.EnrichAsync(draft, args, new(example, [Guid.NewGuid()]), true, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(example, result.Value.ExampleAttachmentId);
        Assert.Null(result.Value.Content.GetProperty("samples").GetString());
        var wire = FormAuthoringPublicPreview.Project(result.Value.Content, null, result.Value.ExamplePreview, false)!.Value;
        var sample = Assert.Single(wire.GetProperty("samples").EnumerateArray());
        Assert.Equal(current, sample.GetProperty("fieldId").GetGuid());
        Assert.Equal("Read", sample.GetProperty("state").GetString());
        Assert.Contains("REM-4", sample.GetProperty("proposed").GetRawText(), StringComparison.Ordinal);
        Assert.False(wire.TryGetProperty("similarTemplate", out _));
    }
}
