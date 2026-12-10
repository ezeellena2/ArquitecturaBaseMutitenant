using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Los campos de un catálogo como los guarda la base (E13): el jsonb de los campos, también los quitados, el de la presentación y
/// cuántas opciones tienen un valor de cada clave, activas y dadas de baja, contadas con un solo <c>GROUP BY</c>.
/// </summary>
public sealed record FormCatalogFieldsRow(string FieldsJson, string Presentation, IReadOnlyDictionary<string, int> ValuesCount);

/// <summary>El jsonb de los campos, también los quitados, y el de la presentación de un catálogo, sin contar valores (E13).</summary>
public sealed record FormCatalogPresentationRow(string FieldsJson, string Presentation);

/// <summary>Un catálogo de la organización consultado al validar campos «De un catálogo» (111) o preguntas de catálogo (E14, §6b.1).</summary>
public sealed record FormCatalogFieldSourceRow(Guid Id, string Name, FormCatalogSource Source, bool IsActive,
    FormCatalogValueType ValueType = FormCatalogValueType.Text);

/// <summary>Las referencias que valida la lógica del formulario. Las opciones ausentes y las dadas de baja se distinguen.</summary>
public sealed record FormCatalogLogicRow(Guid Id, FormCatalogSource Source, IReadOnlyList<FormCatalogField> Fields,
    IReadOnlyDictionary<Guid, bool> OptionStates);

/// <summary>
/// Uso de un campo de opciones de un catálogo en la presentación propia de una pregunta de formulario (E14, §5 y T22) o, con
/// <see cref="ByFilter"/>, en uno de sus filtros por destinatario (E16).
/// </summary>
public sealed record FormCatalogFieldUsageRow(Guid CatalogFieldId, FormCatalogFieldUsage Usage, bool ByFilter = false,
    bool ByCalculation = false)
{
    public override string ToString() => nameof(FormCatalogFieldUsageRow);
}
