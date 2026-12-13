using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormAuthoringQuestionChangesTests
{
    [Fact]
    public void Marks_added_and_edited_questions_in_corrected_order_including_only_one_extra_duplicate()
    {
        var name = Question("Nombre");
        var date = Question("Fecha");
        var zone = Question("Zona") with { Type = FormQuestionType.Choice, Options = [new(Guid.NewGuid(), "Centro")] };
        var removed = Question("Referencia");
        var added = Question("Descripción");
        var duplicate = Question("Zona") with { Type = zone.Type, Options = [new(Guid.NewGuid(), "Centro")] };
        var choiceWithFreshIds = duplicate with { FieldId = Guid.NewGuid() };
        var requiredName = name with { Required = true };

        var changed = FormAuthoringQuestionChanges.Find(
            FormAuthoringJson.Write(new { questions = new[] { name, date, zone, removed } }),
            FormAuthoringJson.Write(new { questions = new[] { date, added, requiredName, choiceWithFreshIds, duplicate } }),
            default);

        Assert.Equal(new[] { added.FieldId, requiredName.FieldId, duplicate.FieldId }, changed);
    }

    [Fact]
    public void Domain_reemits_local_aliases_without_marking_the_unchanged_dependent_question()
    {
        var prompt = new FormQuestionInput(null, FormQuestionType.YesNo, "¿Tiene autorización?", null, false,
            null, null, null, null, null, null, null, ClientFieldId: Guid.NewGuid());
        var detail = new FormQuestionInput(null, FormQuestionType.ShortText, "Motivo", null, true,
            null, null, null, null, null, null, null,
            VisibleIf: [new(prompt.ClientFieldId, FormConditionOperators.In, ["false"])], ClientFieldId: Guid.NewGuid());
        var first = new CreateFormRequest("Visita", "VIS", FormAudience.Employees, "Enviar", [prompt, detail], []);
        var original = Build(first);
        var firstFields = original.GetProperty("questions");
        var changedPrompt = prompt with { ClientFieldId = firstFields[0].GetProperty("fieldId").GetGuid(), Label = "¿Tiene permiso?" };
        var sameDetail = detail with
        {
            ClientFieldId = firstFields[1].GetProperty("fieldId").GetGuid(),
            VisibleIf = [new(changedPrompt.ClientFieldId, FormConditionOperators.In, ["false"])],
        };
        var second = first with { Questions = [changedPrompt, sameDetail] };
        var corrected = Build(second);

        var changes = FormAuthoringQuestionChanges.Find(original, corrected, FormAuthoringJson.Write(second));

        Assert.Equal(new[] { corrected.GetProperty("questions")[0].GetProperty("fieldId").GetGuid() }, changes);
    }

    private static System.Text.Json.JsonElement Build(CreateFormRequest request)
    {
        var result = FormDraftEditor.BuildNewDraft(request);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var definition = result.Value.ReadDraft();
        var questions = FormDraftEditor.ToQuestionResponses(definition.Questions,
            new Dictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>());
        return FormAuthoringJson.Write(new { questions });
    }

    private static FormQuestionResponse Question(string label) =>
        new(Guid.NewGuid(), FormQuestionType.ShortText, label, null, false, null, null, null, null, null, null, []);
}
