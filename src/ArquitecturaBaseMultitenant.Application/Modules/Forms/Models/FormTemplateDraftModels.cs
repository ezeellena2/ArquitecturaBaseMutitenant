using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>El paquete del editor usa identidades locales fijas para que los valores y las reglas se puedan copiar juntos.</summary>
public sealed record FormTemplateDraft(string? Name, string? Description, string? SuggestedPrefix, string? SubmitLabel,
    FormAudience Audience, IReadOnlyList<FormTemplateQuestion> Questions, IReadOnlyList<FormDraftTitle> Titles,
    IReadOnlyList<FormTemplateCatalog> Catalogs, IReadOnlyList<FormTemplateRule> Rules,
    FormTemplatePdfDesign? PdfDesign = null, int Format = FormTemplateLimits.Format)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormReadingResponse? Reading { get; init; }

    /// <summary>Clave de carpeta del sistema para estándares (E26); ausente en plantillas comunes (ADR 0060).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SystemFolderKey { get; init; }

    private static readonly JsonSerializerOptions StoredJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public FormTemplatePackage ToPackage() =>
        FormTemplatePackage.Read(JsonSerializer.Serialize(this with { Name = Name?.Trim() }, StoredJson));

    /// <summary>
    /// El borrador entra entero en un solo pedido y no pasa por la limpieza de los <c>*HttpInput</c>: cada texto, a cualquier
    /// profundidad, se limpia como uno de un pedido antes de comprobarlo y guardarlo (textos-libres, nivel 1).
    /// </summary>
    public FormTemplateDraft Clean() =>
        Read(TextNormalizer.CleanJson(JsonSerializer.SerializeToElement(this, StoredJson)).GetRawText());

    public static FormTemplateDraft Read(string json) =>
        JsonSerializer.Deserialize<FormTemplateDraft>(json, StoredJson)
        ?? throw new InvalidOperationException("The form template draft is empty.");

    public override string ToString() => nameof(FormTemplateDraft);
}

public sealed record FormTemplateQuestion(Guid FieldId, FormQuestionType Type, string Label, bool Required, string? Help = null,
    int? MaxLength = null, int? Decimals = null, int? MinSelections = null, int? MaxSelections = null, Guid? CatalogRef = null,
    FormTemplateCatalogPresentation? Presentation = null, IReadOnlyList<FormDraftChoice>? Options = null,
    IReadOnlyList<FormTemplateAnswerFilter>? RecipientFilters = null, FormPhotoSource? PhotoSource = null,
    int? MinFiles = null, int? MaxFiles = null, IReadOnlyList<FormLogicConditionInput>? VisibleIf = null,
    FormCalculationInput? Calculation = null, FormRowsInput? Rows = null, Guid? RowsOf = null)
{
    public override string ToString() => nameof(FormTemplateQuestion);
}

public sealed record FormTemplateAnswerFilter(Guid FieldId, FormTemplateFilterMode Mode, Guid SourceFieldId);

public enum FormTemplateFilterMode
{
    [JsonStringEnumMemberName("answer")] Answer,
}

public sealed record FormTemplateCatalog(Guid CatalogRef, string Name, FormCatalogSource Source, FormCatalogValueType ValueType,
    IReadOnlyList<FormTemplateCatalogField> Fields, IReadOnlyList<FormTemplateCatalogItem> Items, FormTemplateCatalogPresentation? Presentation = null)
{
    public override string ToString() => nameof(FormTemplateCatalog);
}

public sealed record FormTemplateCatalogField(Guid Id, string Key, string Name, FormCatalogFieldType Type, FormCatalogFieldRole Role,
    bool Required, bool Unique, Guid? SourceCatalogRef = null, int? MaxLength = null, string? Min = null, string? Max = null);

public sealed record FormTemplateCatalogItem(string Code, string Text, string? Detail = null, string? Value = null,
    IReadOnlyDictionary<Guid, JsonElement?>? Fields = null)
{
    public override string ToString() => nameof(FormTemplateCatalogItem);
}

public sealed record FormTemplateCatalogPresentation(IReadOnlyList<string> Title, IReadOnlyList<string> Description);

/// <summary>Un ejemplo de regla contiene referencias de la plantilla y omite destinatarios concretos de una organización.</summary>
public sealed record FormTemplateRule(FormRuleEvent Event, IReadOnlyList<FormTemplateRuleCondition> Conditions,
    IReadOnlyList<FormTemplateRuleAction> Actions)
{
    public override string ToString() => nameof(FormTemplateRule);
}

public sealed record FormTemplateRuleCondition(Guid FieldId, string Operator, IReadOnlyList<string> Values, Guid? CatalogRef = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unavailable { get; init; }

    public override string ToString() => nameof(FormTemplateRuleCondition);
}

public sealed record FormTemplateRuleAction(FormRuleActionKind Kind, string? RoleHint = null, string? Text = null,
    Guid? FieldId = null, FormTemplateEmailRecipient? EmailRecipient = null, bool? AttachPdf = null,
    bool? SubmitterMayDecide = null, bool? RejectReasonRequired = null)
{
    public override string ToString() => nameof(FormTemplateRuleAction);
}

public sealed record FormTemplateEmailRecipient(FormEmailRecipientKind Kind, Guid? FieldId = null);

public sealed record FormTemplatePdfDesign(string Name, FormPdfStyle Style, bool IncludeOrganizationHeader,
    IReadOnlyList<FormPdfSection> Sections, bool IncludePhotos, bool IncludeApprover, IReadOnlyList<string> Signatures, string? Footer)
{
    public override string ToString() => nameof(FormTemplatePdfDesign);
}
