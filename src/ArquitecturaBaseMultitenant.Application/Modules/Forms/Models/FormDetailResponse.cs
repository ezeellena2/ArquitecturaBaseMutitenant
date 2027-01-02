using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// El detalle de un formulario (E14, §5): su borrador actual, si el prefijo ya quedó fijo, la versión activa, la última publicación,
/// permisos de quien consulta, si hay un número de WhatsApp conectado y quién guardó el borrador por última vez. El ciclo de vida
/// (E17): quién lo dio de baja y cuándo, si tiene respuestas (<c>LastRecordNumber &gt; 0</c>) y, dado de baja, el retiro de WhatsApp.
/// </summary>
public sealed record FormDetailResponse(Guid Id, string Name, string Prefix, bool PrefixLocked, FormAudience Audience,
    string SubmitLabel, IReadOnlyList<FormQuestionResponse> Questions, IReadOnlyList<FormSectionTitleResponse> Titles,
    FormActiveVersionResponse? ActiveVersion, FormPublicationResponse? Publication, bool CanManage, bool CanPublish,
    bool HasConnectedNumber, DateTime ModifiedAtUtc, string? ModifiedBy, uint Version,
    FormDeactivatedResponse? Deactivated, bool HasRecords, FormRetirementResponse? Retirement)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IconEditingEnabled { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxFileMiB { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AppOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OfferWhen { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormReadingResponse? Reading { get; init; }
    public FormReadingTemplateResponse? ReadingTemplate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoLoad { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AutoLoadBlockedReason { get; init; }

    public bool WhatsAppConnected => HasConnectedNumber;

    public override string ToString() => nameof(FormDetailResponse);
}

/// <summary>
/// Una pregunta del borrador (E14, §3 y §5). En «Elegir una» y «Elegir varias» con <see cref="CatalogId"/>, <see cref="Options"/>
/// va vacía y <see cref="Presentation"/> es <c>null</c> (usa la del catálogo) o la propia de la pregunta (T22).
/// <see cref="RecipientFilters"/> son sus filtros por destinatario, con sus nombres (E16); ausente o <c>null</c>, ninguno.
/// </summary>
public sealed record FormQuestionResponse(Guid FieldId, FormQuestionType Type, string Label, string? Help, bool Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentationDetail? Presentation, IReadOnlyList<FormChoiceResponse> Options,
    IReadOnlyList<FormRecipientFilterResponse>? RecipientFilters = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormPhotoSource? PhotoSource { get; init; }

    /// <summary>Nombre del catálogo existente en la vista previa de autoría cuando la persona puede leerlo.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CatalogName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MinFiles { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxFiles { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormLogicConditionInput>? VisibleIf { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormCalculationInput? Calculation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRowsInput? Rows { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RowsOf { get; init; }

    public override string ToString() => nameof(FormQuestionResponse);
}

/// <summary>Una opción propia de una pregunta de selección, con la identidad emitida por el servidor.</summary>
public sealed record FormChoiceResponse(Guid ChoiceId, string Label)
{
    public override string ToString() => nameof(FormChoiceResponse);
}

/// <summary>
/// Un título de sección del formulario (E14, T24): <see cref="Start"/> es cuántas preguntas van antes. Dos con el mismo
/// <see cref="Start"/>, o uno al final, no tienen preguntas debajo y se marcan al comprobar la publicación.
/// </summary>
public sealed record FormSectionTitleResponse(Guid TitleId, string Text, int Start)
{
    public override string ToString() => nameof(FormSectionTitleResponse);
}

/// <summary>La versión activa del formulario, si ya se publicó al menos una vez.</summary>
public sealed record FormActiveVersionResponse(Guid Id, int Number, DateTime PublishedAtUtc,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AppOnly = false);

/// <summary>Guardar el borrador: la versión nueva y las preguntas y los títulos con las identidades emitidas en el mismo orden.</summary>
public sealed record FormDraftUpdatedResponse(uint Version, IReadOnlyList<FormQuestionResponse> Questions,
    IReadOnlyList<FormSectionTitleResponse> Titles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AppOnly = false)
{
    public override string ToString() => nameof(FormDraftUpdatedResponse);
}
