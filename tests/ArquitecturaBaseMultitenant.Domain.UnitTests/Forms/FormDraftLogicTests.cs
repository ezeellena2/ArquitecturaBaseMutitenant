using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormDraftLogicTests
{
    [Fact]
    public void Draft_seals_aliases_in_conditions_formula_and_rows_in_one_save()
    {
        var choice = Guid.CreateVersion7();
        var option = Guid.CreateVersion7();
        var block = Guid.CreateVersion7();
        var child = Guid.CreateVersion7();

        var saved = Create(
        [
            Question(FormQuestionType.Choice) with
            {
                ClientFieldId = choice, Options = [new FormDraftChoiceInput(null, "Compra", option)],
            },
            Question(FormQuestionType.ShortText) with { VisibleIf = [new(choice, "in", [option.ToString("D")])] },
            Question(FormQuestionType.Rows) with { ClientFieldId = block, Rows = new(0, 20) },
            Question(FormQuestionType.Number) with { ClientFieldId = child, RowsOf = block },
            Question(FormQuestionType.Calculation) with
            {
                Calculation = new([new(FormFormulaTokenKind.RowSum, FieldId: child)], null, 2),
            },
        ]);

        Assert.True(saved.IsSuccess);
        var draft = saved.Value.ReadDraft();
        var sealedChoice = draft.Questions[0];
        Assert.NotEqual(choice, sealedChoice.FieldId);
        Assert.NotEqual(option, sealedChoice.Options[0].ChoiceId);
        var condition = Assert.Single(draft.Questions[1].VisibleIf!);
        Assert.Equal(sealedChoice.FieldId, condition.FieldId);
        Assert.Equal(sealedChoice.Options[0].ChoiceId.ToString("D"), Assert.Single(condition.Values));
        Assert.Equal(draft.Questions[2].FieldId, draft.Questions[3].RowsOf);
        Assert.Equal(draft.Questions[3].FieldId, Assert.Single(draft.Questions[4].Calculation!.Tokens).FieldId);
        Assert.DoesNotContain(option.ToString("D"), draft.ToJson(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(choice.ToString("D"), draft.ToJson(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(block.ToString("D"), draft.ToJson(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(child.ToString("D"), draft.ToJson(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(FormDraftLogic.FindPublicationIssues(draft.Questions));
    }

    [Fact]
    public void Draft_rejects_aliased_options_when_the_reference_names_a_different_question()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var firstOption = Guid.CreateVersion7();
        var secondOption = Guid.CreateVersion7();
        var invalid = Create(
        [
            Question(FormQuestionType.Choice) with { ClientFieldId = first, Options = [new(null, "Uno", firstOption)] },
            Question(FormQuestionType.Choice) with { ClientFieldId = second, Options = [new(null, "Dos", secondOption)] },
            Question(FormQuestionType.ShortText) with { VisibleIf = [new(second, "in", [firstOption.ToString("D")])] },
        ]);
        Assert.Equal(FormDraftErrors.ConditionInvalidCode, invalid.Error.Code);
    }

    [Fact]
    public void Draft_rejects_duplicate_and_empty_aliases()
    {
        var alias = Guid.CreateVersion7();
        Assert.Equal(FormDraftErrors.QuestionInvalidCode,
            Create([Question(FormQuestionType.Number) with { ClientFieldId = Guid.Empty }]).Error.Code);
        Assert.Equal(FormDraftErrors.QuestionInvalidCode,
            Create([Question(FormQuestionType.Number) with { ClientFieldId = alias },
                Question(FormQuestionType.Number) with { ClientFieldId = alias }]).Error.Code);
        Assert.Equal(FormDraftErrors.QuestionInvalidCode,
            Create([Question(FormQuestionType.Choice) with
            {
                Options = [new(null, "Uno", alias), new(null, "Dos", alias)],
            }]).Error.Code);
    }

    [Theory]
    [InlineData(FormQuestionType.Photo)]
    [InlineData(FormQuestionType.Document)]
    public void Draft_accepts_conditions_about_presence_of_an_earlier_file(FormQuestionType type)
    {
        var file = Guid.CreateVersion7();
        var saved = Create([
            Question(type) with
            {
                ClientFieldId = file, MinFiles = 0, MaxFiles = 1,
                PhotoSource = type == FormQuestionType.Photo ? FormPhotoSource.CameraOrGallery : null,
            },
            Question(FormQuestionType.ShortText) with { VisibleIf = [new(file, "answered", [])] },
            Question(FormQuestionType.ShortText) with { VisibleIf = [new(file, "unanswered", [])] },
        ]);

        Assert.True(saved.IsSuccess);
        Assert.Empty(FormDraftLogic.FindPublicationIssues(saved.Value.ReadDraft().Questions));
    }

    [Fact]
    public void Draft_preserves_a_previously_valid_reference_when_its_question_is_removed()
    {
        var alias = Guid.CreateVersion7();
        var saved = Create([
            Question(FormQuestionType.Number) with { ClientFieldId = alias },
            Question(FormQuestionType.ShortText) with { VisibleIf = [new(alias, "gte", ["0"])] },
        ]).Value;
        var initial = saved.ReadDraft();
        var edited = saved.SaveDraft("Inspección", "INS", FormAudience.Employees, "Enviar",
            [Question(FormQuestionType.ShortText) with { FieldId = initial.Questions[1].FieldId, VisibleIf = initial.Questions[1].VisibleIf }],
            [], false, new HashSet<Guid>());

        Assert.True(edited.IsSuccess);
        var draft = edited.Value.Draft;
        Assert.Equal(initial.Questions[0].FieldId, Assert.Single(draft.Questions[0].VisibleIf!).FieldId);
        var issue = Assert.Single(FormDraftLogic.FindPublicationIssues(draft.Questions));
        Assert.Equal(FormDraftErrors.ConditionInvalidCode, issue.Error.Code);
    }

    [Fact]
    public void A_block_may_be_empty_in_a_draft_and_only_one_block_is_allowed()
    {
        var block = Question(FormQuestionType.Rows) with { Rows = new(1, 20) };
        var draft = Create([block]).Value.ReadDraft();
        Assert.Equal(FormDraftErrors.RowsEmptyCode, Assert.Single(FormDraftLogic.FindPublicationIssues(draft.Questions)).Error.Code);
        Assert.Equal(FormDraftErrors.RowsInvalidCode, Create([block, block]).Error.Code);
        Assert.Equal(FormDraftErrors.RowsInvalidCode, Create([block with { Rows = new(21, 20) }]).Error.Code);
    }

    [Fact]
    public void Incomplete_expressions_save_as_draft_and_point_to_questions_when_publishing()
    {
        var first = Guid.CreateVersion7();
        var saved = Create([
            Question(FormQuestionType.Number) with { ClientFieldId = first },
            Question(FormQuestionType.ShortText) with { VisibleIf = [new(first, "gte", [])] },
            Question(FormQuestionType.Calculation) with
            {
                Calculation = new([new(FormFormulaTokenKind.Question, FieldId: first),
                    new(FormFormulaTokenKind.Operator, Operator: FormFormulaOperator.Add)], null, 2),
            },
        ]);

        Assert.True(saved.IsSuccess);
        var issues = FormDraftLogic.FindPublicationIssues(saved.Value.ReadDraft().Questions);
        Assert.Equal([FormDraftErrors.ConditionInvalidCode, FormDraftErrors.FormulaInvalidCode], issues.Select(issue => issue.Error.Code));
    }

    private static Result<FormDefinition> Create(IReadOnlyList<FormDraftQuestionInput> questions) =>
        FormDefinition.Create("Inspección", "INS", FormAudience.Employees, "Enviar", questions, []);

    private static FormDraftQuestionInput Question(FormQuestionType type) =>
        new(null, type, "Pregunta", null, false, null, null, null, null, null, null, []);
}
