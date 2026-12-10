namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El contenido sellado que comparten las filas de valores, con independencia de la clave de cada tabla.</summary>
public abstract class FormRecordStoredValue
{
    public FormQuestionType Type { get; protected init; }
    public string? TextValue { get; protected init; }
    public decimal? NumberValue { get; protected init; }
    public string? Currency { get; protected init; }
    public DateOnly? DateValue { get; protected init; }
    public bool? BoolValue { get; protected init; }
    public Guid? ChoiceId { get; protected init; }
    public string? ChoiceLabel { get; protected init; }
    public Guid? CatalogId { get; protected init; }
    public string? ChoiceCode { get; protected init; }
    public string? ChoiceDetail { get; protected init; }
    public string? ChoiceValue { get; protected init; }
    public string? ChoiceFields { get; protected init; }
}
