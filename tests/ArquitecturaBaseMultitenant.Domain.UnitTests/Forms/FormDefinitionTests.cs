using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormDefinitionTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);

    private static FormDraftQuestionInput NewQuestion(FormQuestionType type, string label = "Pregunta", string? help = null,
        bool required = false, int? maxLength = null, int? decimals = null, int? minSelections = null, int? maxSelections = null,
        Guid? catalogId = null, FormCatalogPresentation? presentation = null, IReadOnlyList<FormDraftChoiceInput>? options = null,
        Guid? fieldId = null) =>
        new(fieldId, type, label, help, required, maxLength, decimals, minSelections, maxSelections, catalogId, presentation,
            options ?? []);

    [Fact]
    public void Changing_question_type_issues_a_new_field_identity_and_retired_identities_cannot_return()
    {
        var created = FormDefinition.Create("Visita a cliente", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.ShortText, "Observación", "Breve", required: true, maxLength: 80)], []);
        Assert.True(created.IsSuccess);
        var definition = created.Value;
        var originalFieldId = Assert.Single(definition.ReadDraft().Questions).FieldId;
        Assert.NotEqual(Guid.Empty, originalFieldId);

        // Editar etiqueta, ayuda o largo sin cambiar el tipo conserva la identidad.
        var kept = definition.SaveDraft("Visita a cliente", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.ShortText, "Observación general", "Hasta 100", required: false, maxLength: 100, fieldId: originalFieldId)],
            [], isPrefixLocked: false);
        Assert.True(kept.IsSuccess);
        Assert.True(kept.Value.Changed);
        Assert.Equal(originalFieldId, Assert.Single(kept.Value.Draft.Questions).FieldId);

        // Cambiar el tipo emite una identidad nueva.
        var changedType = definition.SaveDraft("Visita a cliente", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.Number, "Cantidad", decimals: 2, fieldId: originalFieldId)],
            [], isPrefixLocked: false);
        Assert.True(changedType.IsSuccess);
        var newFieldId = Assert.Single(changedType.Value.Draft.Questions).FieldId;
        Assert.NotEqual(originalFieldId, newFieldId);

        // La identidad retirada ya no existe en el borrador y no puede volver.
        var retired = definition.SaveDraft("Visita a cliente", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.Number, "Cantidad", decimals: 2, fieldId: originalFieldId)],
            [], isPrefixLocked: false);
        Assert.True(retired.IsFailure);
        FieldErrorAssert.Same(FormDraftErrors.QuestionInvalid(0), retired.Error);
    }

    [Fact]
    public void Switching_between_single_and_multi_choice_issues_a_new_identity_while_changing_the_range_preserves_it()
    {
        var definition = FormDefinition.Create("Control", "CTL", FormAudience.Employees, "Mandar",
        [
            NewQuestion(FormQuestionType.Choice, "Fallas", required: true, options:
            [
                new FormDraftChoiceInput(null, "Motor"),
                new FormDraftChoiceInput(null, "Frenos"),
                new FormDraftChoiceInput(null, "Luces"),
            ]),
        ], []).Value;

        var singleQuestion = Assert.Single(definition.ReadDraft().Questions);
        var singleFieldId = singleQuestion.FieldId;
        var singleChoiceIds = singleQuestion.Options.Select(option => option.ChoiceId).ToArray();
        Assert.Equal(3, singleChoiceIds.Distinct().Count());

        // Pasar de «elegir una» a «elegir varias» emite otra identidad (también cuando el editor manda los choiceId actuales).
        var toMulti = definition.SaveDraft("Control", "CTL", FormAudience.Employees, "Mandar",
        [
            NewQuestion(FormQuestionType.MultiChoice, "Fallas", required: true, minSelections: 1, maxSelections: 2,
                fieldId: singleFieldId,
                options: [.. singleQuestion.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label))]),
        ], [], isPrefixLocked: false);
        Assert.True(toMulti.IsSuccess);
        var multiQuestion = Assert.Single(toMulti.Value.Draft.Questions);
        Assert.NotEqual(singleFieldId, multiQuestion.FieldId);
        Assert.Empty(multiQuestion.Options.Select(option => option.ChoiceId).Intersect(singleChoiceIds));

        // Cambiar el rango (de 1..2 a 0..3, pasando a opcional) conserva la identidad de la pregunta y de sus opciones.
        var rangeChanged = definition.SaveDraft("Control", "CTL", FormAudience.Employees, "Mandar",
        [
            NewQuestion(FormQuestionType.MultiChoice, "Fallas", required: false, minSelections: 0, maxSelections: 3,
                fieldId: multiQuestion.FieldId,
                options: [.. multiQuestion.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label))]),
        ], [], isPrefixLocked: false);
        Assert.True(rangeChanged.IsSuccess);
        var afterRange = Assert.Single(rangeChanged.Value.Draft.Questions);
        Assert.Equal(multiQuestion.FieldId, afterRange.FieldId);
        Assert.Equal(multiQuestion.Options.Select(option => option.ChoiceId), afterRange.Options.Select(option => option.ChoiceId));

        // Volver de «elegir varias» a «elegir una» también emite una identidad nueva.
        var backToSingle = definition.SaveDraft("Control", "CTL", FormAudience.Employees, "Mandar",
        [
            NewQuestion(FormQuestionType.Choice, "Fallas", required: false, fieldId: afterRange.FieldId,
                options: [.. afterRange.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label))]),
        ], [], isPrefixLocked: false);
        Assert.True(backToSingle.IsSuccess);
        Assert.NotEqual(afterRange.FieldId, Assert.Single(backToSingle.Value.Draft.Questions).FieldId);
    }

    [Theory]
    [InlineData(-1, 2, true)]
    [InlineData(0, 0, false)]
    [InlineData(3, 2, true)]
    [InlineData(1, 21, true)]
    [InlineData(0, 2, true)]
    [InlineData(1, 2, false)]
    public void Multi_choice_rejects_out_of_bounds_ranges_or_required_mismatch(int minSelections, int maxSelections, bool required)
    {
        var result = FormDefinition.Create("Control", "CTL", FormAudience.Employees, "Mandar",
        [
            NewQuestion(FormQuestionType.MultiChoice, "Fallas", required: required, minSelections: minSelections,
                maxSelections: maxSelections, options: [new FormDraftChoiceInput(null, "Motor")]),
        ], []);

        Assert.True(result.IsFailure);
        FieldErrorAssert.Same(FormDraftErrors.QuestionInvalid(0), result.Error);
    }

    [Fact]
    public void Changing_catalog_on_a_published_question_issues_a_new_field_identity_and_catalog_questions_reject_own_options()
    {
        var catalogA = Guid.CreateVersion7();
        var catalogB = Guid.CreateVersion7();
        var definition = FormDefinition.Create("Pedido", "PED", FormAudience.Customers, "Enviar",
            [NewQuestion(FormQuestionType.Choice, "Producto", required: true, catalogId: catalogA)], []).Value;
        var fieldId = Assert.Single(definition.ReadDraft().Questions).FieldId;

        var withOwnOptions = definition.SaveDraft("Pedido", "PED", FormAudience.Customers, "Enviar",
        [
            NewQuestion(FormQuestionType.Choice, "Producto", required: true, catalogId: catalogA, fieldId: fieldId,
                options: [new FormDraftChoiceInput(null, "A")]),
        ], [], isPrefixLocked: false);
        Assert.True(withOwnOptions.IsFailure);
        FieldErrorAssert.Same(FormDraftErrors.QuestionInvalid(0), withOwnOptions.Error);

        // Si la pregunta ya está publicada, cambiar de catálogo emite un FieldId nuevo (T17).
        var changedCatalog = definition.SaveDraft("Pedido", "PED", FormAudience.Customers, "Enviar",
            [NewQuestion(FormQuestionType.Choice, "Producto", required: true, catalogId: catalogB, fieldId: fieldId)],
            [], isPrefixLocked: false, publishedFieldIds: new HashSet<Guid> { fieldId });
        Assert.True(changedCatalog.IsSuccess);
        Assert.NotEqual(fieldId, Assert.Single(changedCatalog.Value.Draft.Questions).FieldId);
    }

    [Fact]
    public void Saving_without_changes_does_not_mutate_columns_and_omits_empty_titles_in_json()
    {
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.YesNo, "¿Conforme?", required: true)], []).Value;
        Assert.DoesNotContain("\"titles\"", definition.Draft, StringComparison.Ordinal);
        var beforeDraft = definition.Draft;
        var question = Assert.Single(definition.ReadDraft().Questions);

        var unchanged = definition.SaveDraft("Visita", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.YesNo, "¿Conforme?", required: true, fieldId: question.FieldId)],
            [], isPrefixLocked: false);

        Assert.True(unchanged.IsSuccess);
        Assert.False(unchanged.Value.Changed);
        Assert.Same(beforeDraft, definition.Draft);
    }

    [Theory]
    [InlineData("VIS", true)]
    [InlineData("A", true)]
    [InlineData("FORM2026ABCD", true)]
    [InlineData("", false)]
    [InlineData("vis", false)]
    [InlineData("1VIS", false)]
    [InlineData("VIS-1", false)]
    [InlineData("ÁRB", false)]
    [InlineData("ABCDEFGHIJKLM", false)]
    public void Prefix_validates_format_and_suggests_unaccented_uppercase_letters_with_numeric_disambiguation(string prefix, bool valid)
    {
        Assert.Equal(valid, FormDefinition.IsValidPrefix(prefix));
        var created = FormDefinition.Create("Visita", prefix, FormAudience.Both, "Enviar", [], []);
        Assert.Equal(valid, created.IsSuccess);
        if (!valid) FieldErrorAssert.Same(FormDefinitionErrors.PrefixInvalid, created.Error);

        Assert.Equal("VIS", FormDefinition.SuggestPrefix("Visita a cliente"));
        Assert.Equal("ARB", FormDefinition.SuggestPrefix("Árboles del sur"));
        Assert.Equal("FRM", FormDefinition.SuggestPrefix("123 ---"));
        Assert.Equal("VIS2", FormDefinition.SuggestPrefix("Visita a cliente", new HashSet<string>(StringComparer.Ordinal) { "VIS" }));
        Assert.Equal("VIS3", FormDefinition.SuggestPrefix("Visita a cliente", new HashSet<string>(StringComparer.Ordinal) { "VIS", "VIS2" }));
    }

    [Fact]
    public void Prefix_can_change_until_locked_and_once_locked_keeps_same_prefix_but_rejects_a_different_one()
    {
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        Assert.False(state.IsPrefixLocked);

        Assert.True(definition.ChangePrefix("VCL", state.IsPrefixLocked).IsSuccess);
        Assert.Equal("VCL", definition.Prefix);

        state.LockPrefix(NowUtc);
        state.LockPrefix(NowUtc.AddMinutes(5));
        Assert.True(state.IsPrefixLocked);
        Assert.Equal(NowUtc, state.PrefixLockedAtUtc);

        // Conservar el mismo prefijo al guardar el borrador no falla aunque esté fijo.
        Assert.True(definition.ChangePrefix("VCL", state.IsPrefixLocked).IsSuccess);
        var locked = definition.ChangePrefix("OTRO", state.IsPrefixLocked);
        Assert.True(locked.IsFailure);
        FieldErrorAssert.Same(FormDefinitionErrors.PrefixLocked, locked.Error);
    }

    [Fact]
    public void State_numbers_records_sequentially_and_formats_display_number_with_six_digits()
    {
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        Assert.Equal(0, state.LastRecordNumber);
        Assert.Null(state.ActiveVersionId);
        Assert.IsAssignableFrom<ITenantOwned>(state);
        Assert.False(typeof(IVersioned).IsAssignableFrom(typeof(FormDefinitionState)));
        Assert.False(typeof(IAuditable).IsAssignableFrom(typeof(FormDefinitionState)));

        Assert.Equal(1, state.IssueNextNumber());
        Assert.Equal(2, state.IssueNextNumber());
        for (var i = 0; i < 121; i++) state.IssueNextNumber();
        Assert.Equal(123, state.LastRecordNumber);
        Assert.Equal("VIS-000123", FormRecord.FormatDisplayNumber(definition.Prefix, state.LastRecordNumber));
    }

    [Fact]
    public void Sealing_a_version_computes_canonical_sha256_and_rejects_incomplete_drafts_or_dangling_titles()
    {
        var authorId = Guid.CreateVersion7();
        var incomplete = FormDefinition.Create("", "VIS", FormAudience.Both, "", [], []).Value;
        var failEmpty = FormVersion.Seal(incomplete, 1, authorId, NowUtc);
        Assert.True(failEmpty.IsFailure);
        Assert.Equal(FormPublicationErrors.IncompleteCode, failEmpty.Error.Code);

        var withDanglingTitle = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.ShortText, "Comentario")],
            [new FormDraftTitleInput(null, "Primero", Start: 0), new FormDraftTitleInput(null, "Segundo", Start: 0), new FormDraftTitleInput(null, "Cierre", Start: 1)]).Value;
        var failTitle = FormVersion.Seal(withDanglingTitle, 1, authorId, NowUtc);
        Assert.True(failTitle.IsFailure);
        Assert.Equal(FormPublicationErrors.IncompleteCode, failTitle.Error.Code);
        var incompleteValidation = Assert.IsType<ArquitecturaBaseMultitenant.Domain.Results.ValidationError>(failTitle.Error);
        Assert.Contains("titles.0.start", incompleteValidation.Errors.Keys);
        Assert.DoesNotContain("titles.1.start", incompleteValidation.Errors.Keys);
        Assert.Contains("titles.2.start", incompleteValidation.Errors.Keys);

        // Un orden decreciente de Start o elementos nulos en preguntas se rechazan con error de validación, nunca con 500.
        var outOfOrderTitles = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.ShortText, "P1"), NewQuestion(FormQuestionType.ShortText, "P2")],
            [new FormDraftTitleInput(null, "B", Start: 2), new FormDraftTitleInput(null, "A", Start: 0)]);
        Assert.True(outOfOrderTitles.IsFailure);
        Assert.True(FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [null!], []).IsFailure);

        var complete = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar",
            [NewQuestion(FormQuestionType.ShortText, "Comentario", required: true, maxLength: 80)], []).Value;
        var sealedResult = FormVersion.Seal(complete, 1, authorId, NowUtc);
        Assert.True(sealedResult.IsSuccess);
        var version = sealedResult.Value;
        Assert.Equal(64, version.ContentHash.Length);
        Assert.Equal(complete.ComputeContentHash(), version.ContentHash);
        Assert.Null(version.TitlesJson);
        Assert.Empty(version.ReadTitles());
        Assert.Single(version.ReadQuestions());
    }
}
