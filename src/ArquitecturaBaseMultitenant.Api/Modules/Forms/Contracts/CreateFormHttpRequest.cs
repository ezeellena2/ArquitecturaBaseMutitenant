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
/// mismo orden. <c>presentation</c> es <c>null</c> (la del catálogo) o la forma de la E13.
/// </summary>
public sealed record FormQuestionHttpInput(Guid? FieldId, FormQuestionType? Type, string? Label, string? Help, bool? Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentationHttpInput? Presentation, IReadOnlyList<FormChoiceHttpInput>? Options)
{
    public override string ToString() => nameof(FormQuestionHttpInput);
}

/// <summary>Una opción propia de una pregunta de selección; una nueva viaja sin <c>choiceId</c>.</summary>
public sealed record FormChoiceHttpInput(Guid? ChoiceId, string? Label)
{
    public override string ToString() => nameof(FormChoiceHttpInput);
}

/// <summary>Un título de sección del borrador (E14, T24): <c>start</c> es cuántas preguntas van antes; uno nuevo viaja sin <c>titleId</c>.</summary>
public sealed record FormSectionTitleHttpInput(Guid? TitleId, string? Text, int? Start)
{
    public override string ToString() => nameof(FormSectionTitleHttpInput);
}
