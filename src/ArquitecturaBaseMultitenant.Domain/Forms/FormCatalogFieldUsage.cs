namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>En qué parte del formulario se usa un campo de las opciones de un catálogo (E14, §5).</summary>
public enum FormCatalogFieldUsageVersion
{
    Draft,
    Active,
}

/// <summary>
/// Un formulario y una pregunta que usan un campo de las opciones de un catálogo en su presentación (E14, §5 y T22), para mostrarlo
/// al quitar el campo y llevar a la pregunta. Sin <c>forms.read</c>, no se exponen nombres ni identidades.
/// </summary>
public sealed record FormCatalogFieldUsage(Guid FormId, string FormName, Guid FieldId, string QuestionLabel,
    FormCatalogFieldUsageVersion Version)
{
    public override string ToString() => nameof(FormCatalogFieldUsage);
}
