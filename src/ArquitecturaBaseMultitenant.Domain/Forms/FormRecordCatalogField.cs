using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un campo de catálogo que selló alguna respuesta de una pregunta de un formulario (E15, §Datos, F15): las subcolumnas
/// «pregunta · campo» de la planilla salen de esta tabla sin recorrer las respuestas, y la captura la escribe sin duplicar.
/// </summary>
public sealed class FormRecordCatalogField : ITenantOwned
{
    private FormRecordCatalogField() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid FieldId { get; private set; }
    public Guid CatalogFieldId { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public FormCatalogFieldType Type { get; private set; }
    public int Position { get; private set; }

    public static FormRecordCatalogField Create(
        Guid definitionId,
        Guid fieldId,
        Guid catalogFieldId,
        string key,
        string name,
        FormCatalogFieldType type,
        int position)
    {
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        if (fieldId == Guid.Empty) throw new ArgumentException("A field id is required.", nameof(fieldId));
        if (catalogFieldId == Guid.Empty) throw new ArgumentException("A catalog field id is required.", nameof(catalogFieldId));
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var cleanKey = key.Trim();
        var cleanName = name.Trim();
        if (cleanKey.Length > FormsTextLimits.FieldKey)
            throw new ArgumentException("Key exceeds its maximum length.", nameof(key));
        if (cleanName.Length > FormsTextLimits.FieldName)
            throw new ArgumentException("Name exceeds its maximum length.", nameof(name));
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        ArgumentOutOfRangeException.ThrowIfNegative(position);

        return new FormRecordCatalogField
        {
            DefinitionId = definitionId,
            FieldId = fieldId,
            CatalogFieldId = catalogFieldId,
            Key = cleanKey,
            Name = cleanName,
            Type = type,
            Position = position,
        };
    }
}
