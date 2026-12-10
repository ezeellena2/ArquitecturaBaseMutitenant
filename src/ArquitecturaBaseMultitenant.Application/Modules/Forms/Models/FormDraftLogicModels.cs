using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Forma HTTP de la condición antes de resolver las identidades del borrador.</summary>
public sealed record FormLogicConditionInput(Guid? FieldId, string? Operator, IReadOnlyList<string>? Values)
{
    public override string ToString() => nameof(FormLogicConditionInput);
}

/// <summary>Las piezas de una fórmula en su orden original. Un número fijo se escribe como decimal canónico.</summary>
public sealed record FormCalculationInput(IReadOnlyList<FormFormulaTokenInput>? Tokens,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Currency, int? Decimals)
{
    public override string ToString() => nameof(FormCalculationInput);
}

public sealed record FormFormulaTokenInput(string? Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Value = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? FieldId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CatalogFieldId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Op = null)
{
    public override string ToString() => nameof(FormFormulaTokenInput);
}

/// <summary>Límites de cuántos ítems admite el bloque de la respuesta.</summary>
public sealed record FormRowsInput(int? MinRows, int? MaxRows);
