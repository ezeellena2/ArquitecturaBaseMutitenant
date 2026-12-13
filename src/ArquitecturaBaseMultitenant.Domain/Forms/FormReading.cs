using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Configuración publicable de lectura; sus preguntas se identifican por la clave estable del borrador.</summary>
public sealed record FormReading(string Recognition, bool WrittenByAi, IReadOnlyList<FormReadingField> Fields,
    IReadOnlyList<Guid> DuplicateFieldIds, Guid? AttachmentFieldId)
{
    public string ToJson() => JsonSerializer.Serialize(this, FormDraft.JsonOptions);

    public static FormReading? Read(string? value) => value is null ? null : JsonSerializer.Deserialize<FormReading>(value, FormDraft.JsonOptions);

    public override string ToString() => nameof(FormReading);
}

public sealed record FormReadingField(Guid FieldId, string Data, IReadOnlyList<FormFixedValidation> Validations, FormReadingCatalog? CatalogMatch)
{
    // Es metadato del servidor. El valor se sella desde una plantilla y el pedido de guardar nunca lo acepta.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormFixedValidation>? LockedValidations { get; init; }

    public override string ToString() => nameof(FormReadingField);
}

public sealed record FormReadingCatalog(Guid CatalogId, Guid? CatalogFieldId);
