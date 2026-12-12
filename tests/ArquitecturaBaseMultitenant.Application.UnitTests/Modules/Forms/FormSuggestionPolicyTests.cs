using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormSuggestionPolicyTests
{
    [Fact]
    public void A_suggestion_requires_the_same_recipient_and_compatible_scalar_questions()
    {
        var from = Question(FormQuestionType.ShortText);
        var to = Question(FormQuestionType.ShortText);
        var source = Form(FormAudience.Customers, from);
        var target = Form(FormAudience.Both, to);
        var suggestion = new FormSuggestion(Guid.NewGuid(), target.Id, FormSuggestionMode.Always, [], [new(from.FieldId, to.FieldId)]);

        Assert.True(FormSuggestionPolicy.Check(source, [suggestion], [target], []).IsSuccess);
        Assert.True(FormSuggestionPolicy.Check(source, [suggestion], [target with { Audience = FormAudience.Employees }], []).IsFailure);
        Assert.True(FormSuggestionPolicy.Check(source, [suggestion], [target with { QuestionsJson = Questions(to with { Type = FormQuestionType.Number }) }], []).IsFailure);
        Assert.True(FormSuggestionPolicy.Check(source, [suggestion], [target with { QuestionsJson = Questions(to with { RowsOf = Guid.NewGuid() }) }], []).IsFailure);
    }

    [Fact]
    public void Unavailable_destinations_can_be_preserved_but_cannot_be_newly_selected()
    {
        var source = Form(FormAudience.Customers, Question(FormQuestionType.ShortText));
        var target = Form(FormAudience.Customers, Question(FormQuestionType.ShortText)) with { AppOnly = true };
        var suggestion = new FormSuggestion(Guid.NewGuid(), target.Id, FormSuggestionMode.Assistant, [], []);

        Assert.True(FormSuggestionPolicy.Check(source, [suggestion], [target], []).IsFailure);
        Assert.True(FormSuggestionPolicy.Check(source, [suggestion], [target], [suggestion]).IsSuccess);
        Assert.True(FormSuggestionPolicy.Check(source, [suggestion with { Mode = FormSuggestionMode.Always }], [target], [suggestion]).IsFailure);

        var excessive = Enumerable.Range(0, FormSuggestionLimits.PerForm + 1).Select(_ => suggestion with { Id = Guid.NewGuid() }).ToArray();
        Assert.True(FormSuggestionPolicy.Check(source, excessive, [target], []).IsFailure);
    }

    [Fact]
    public void Two_choices_of_the_same_type_require_the_same_catalog_or_a_shared_sealed_choice()
    {
        var catalog = Guid.NewGuid();
        var item = new FormDraftChoice(Guid.NewGuid(), "Repuesto");
        var source = Question(FormQuestionType.Choice) with { CatalogId = catalog };
        var matching = Question(FormQuestionType.Choice) with { CatalogId = catalog };
        Assert.True(FormSuggestionPolicy.CanMap(source, matching));
        Assert.False(FormSuggestionPolicy.CanMap(source, matching with { CatalogId = Guid.NewGuid() }));
        Assert.True(FormSuggestionPolicy.CanMap(source with { CatalogId = null, Options = [item] }, matching with { CatalogId = null, Options = [item] }));
        Assert.False(FormSuggestionPolicy.CanMap(source with { CatalogId = null, Options = [item] },
            matching with { CatalogId = null, Options = [item with { ChoiceId = Guid.NewGuid() }] }));
    }

    private static FormDraftQuestion Question(FormQuestionType type) =>
        new(Guid.NewGuid(), type, "Dato", null, false, null, null, null, null, null, null, []);

    private static FormSuggestionFormRow Form(FormAudience audience, FormDraftQuestion question) =>
        new(Guid.NewGuid(), "Formulario", audience, false, Guid.NewGuid(), null, Questions(question));

    private static string Questions(FormDraftQuestion question) => (FormDraft.Empty() with { Questions = [question] }).QuestionsToJson();
}
