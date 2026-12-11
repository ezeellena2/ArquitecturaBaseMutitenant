using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Crear un formulario con su primer borrador (E14, K1): igual que «Guardar borrador» del editor. Sin <c>prefix</c>, el servidor
/// propone uno libre a partir del nombre.
/// </summary>
public sealed record CreateFormHttpRequest(string? Name, string? Prefix, FormAudience? Audience, string? SubmitLabel,
    IReadOnlyList<FormQuestionHttpInput>? Questions, IReadOnlyList<FormSectionTitleHttpInput>? Titles)
{
    public override string ToString() => nameof(CreateFormHttpRequest);
}

/// <summary>
/// Una pregunta del borrador (E14, K1): una nueva viaja sin <c>fieldId</c>, y una opción nueva, sin <c>choiceId</c>; vuelven en el
/// mismo orden. <c>presentation</c> es <c>null</c> (la del catálogo) o la forma de la E13. <c>recipientFilters</c> son los filtros
/// por destinatario de una pregunta «De un catálogo» (E16); sin ellos, ninguno.
/// </summary>
public sealed record FormQuestionHttpInput(Guid? FieldId, FormQuestionType? Type, string? Label, string? Help, bool? Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentationHttpInput? Presentation, IReadOnlyList<FormChoiceHttpInput>? Options,
    IReadOnlyList<FormRecipientFilterHttpInput>? RecipientFilters = null,
    FormPhotoSource? PhotoSource = null, int? MinFiles = null, int? MaxFiles = null,
    IReadOnlyList<FormLogicConditionInput>? VisibleIf = null, FormCalculationInput? Calculation = null,
    FormRowsInput? Rows = null, Guid? RowsOf = null, Guid? ClientFieldId = null)
{
    public override string ToString() => nameof(FormQuestionHttpInput);
}

/// <summary>
/// Un filtro por destinatario (E16): el campo con papel «Filtro» y, con <c>fixed</c>, su <c>value</c> (el valor canónico del
/// campo; en uno «De un catálogo», la identidad de la opción) o, con <c>recipient</c>, el dato de la persona (<c>personDataId</c>).
/// </summary>
public sealed record FormRecipientFilterHttpInput(Guid? FieldId, FormRecipientFilterMode? Mode, Guid? PersonDataId, string? Value,
    Guid? SourceFieldId = null)
{
    /// <summary>Los filtros del pedido como los recibe el servicio; un elemento nulo sigue nulo, para que lo marque el validador.</summary>
    public static IReadOnlyList<FormRecipientFilterInput>? ToInputs(IReadOnlyList<FormRecipientFilterHttpInput>? filters) =>
        filters is null ? null
            : [.. filters.Select(filter => filter is null ? null! : new FormRecipientFilterInput(filter.FieldId, filter.Mode,
                filter.PersonDataId, filter.Value, filter.SourceFieldId))];

    public override string ToString() => nameof(FormRecipientFilterHttpInput);
}

/// <summary>Una opción propia de una pregunta de selección; una nueva viaja sin <c>choiceId</c>.</summary>
public sealed record FormChoiceHttpInput(Guid? ChoiceId, string? Label, Guid? ClientChoiceId = null)
{
    public override string ToString() => nameof(FormChoiceHttpInput);
}

/// <summary>Un título de sección del borrador (E14, T24): <c>start</c> es cuántas preguntas van antes; uno nuevo viaja sin <c>titleId</c>.</summary>
public sealed record FormSectionTitleHttpInput(Guid? TitleId, string? Text, int? Start)
{
    public override string ToString() => nameof(FormSectionTitleHttpInput);
}
