using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Los topes de los filtros por destinatario de una pregunta «De un catálogo» (E16).</summary>
public static class FormRecipientFilterLimits
{
    /// <summary>Filtros de una pregunta: uno por campo con papel «Filtro», sin repetir.</summary>
    public const int MaxFilters = FormCatalogLimits.MaxFields;
    /// <summary>Opciones que muestra «Como si lo recibiera» (E16).</summary>
    public const int PreviewOptions = 20;
    /// <summary>Avisos de una comprobación de la publicación, con el mismo tope que sus problemas.</summary>
    public const int MaxPublicationWarnings = FormLimits.MaxPublicationIssues;
}

/// <summary>
/// Un filtro de una pregunta «De un catálogo» al guardar el borrador, o sin guardar en la vista previa y el máximo (E16): el campo
/// con papel «Filtro» (<see cref="FieldId"/>) y, con <c>fixed</c>, su <see cref="Value"/> (el valor canónico del campo; en uno «De
/// un catálogo», la identidad de la opción) o, con <c>recipient</c>, el dato de la persona (<see cref="PersonDataId"/>).
/// </summary>
public sealed record FormRecipientFilterInput(Guid? FieldId, FormRecipientFilterMode? Mode, Guid? PersonDataId, string? Value,
    Guid? SourceFieldId = null)
{
    public override string ToString() => nameof(FormRecipientFilterInput);
}

/// <summary>
/// Un filtro de una pregunta al leer el borrador (E16), con los nombres del campo, del dato y del valor, porque con solo
/// <c>forms.read</c> no se llega a <c>/person-data/options</c>.
/// </summary>
public sealed record FormRecipientFilterResponse(Guid FieldId, string FieldName, FormRecipientFilterMode Mode, Guid? PersonDataId,
    string? PersonDataName, string? Value, string? ValueLabel,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? SourceFieldId = null)
{
    public override string ToString() => nameof(FormRecipientFilterResponse);
}

/// <summary>Cómo quedó la vista previa de una pregunta filtrada para la persona de ejemplo (E16).</summary>
public enum FormCatalogOfferPreviewStatus
{
    Ready,
    RecipientDataMissing,
    FilterUnavailable,
}

/// <summary>
/// «Como si lo recibiera» (E16): las opciones que vería la persona de ejemplo con los filtros sin guardar de la pregunta. No
/// escribe nada.
/// </summary>
public sealed record FormCatalogOfferPreviewRequest(Guid CatalogId, Guid? SampleMemberId, bool? Multiple,
    IReadOnlyList<FormRecipientFilterInput>? Filters, FormCatalogPresentationDetail? Presentation)
{
    public override string ToString() => nameof(FormCatalogOfferPreviewRequest);
}

/// <summary>
/// El resultado de «Como si lo recibiera» (E16): <see cref="Total"/> es la cantidad exacta y <see cref="Options"/>, hasta 20, con
/// la presentación de la pregunta; <see cref="MissingData"/> es el nombre del dato que le falta a la persona con
/// <c>RecipientDataMissing</c>.
/// </summary>
public sealed record FormCatalogOfferPreviewResponse(FormCatalogOfferPreviewStatus Status, int Total,
    IReadOnlyList<FormCatalogOfferPreviewOption> Options, string? MissingData)
{
    public override string ToString() => nameof(FormCatalogOfferPreviewResponse);
}

/// <summary>Una opción de la vista previa, como la vería la persona en WhatsApp: su título y su descripción.</summary>
public sealed record FormCatalogOfferPreviewOption(string Text, string? Detail)
{
    public override string ToString() => nameof(FormCatalogOfferPreviewOption);
}

/// <summary>El máximo por persona de una pregunta con los filtros sin guardar (E16, precisión 7). No escribe nada.</summary>
public sealed record FormCatalogOfferMaximumsRequest(Guid CatalogId, bool? Multiple, IReadOnlyList<FormRecipientFilterInput>? Filters)
{
    public override string ToString() => nameof(FormCatalogOfferMaximumsRequest);
}

/// <summary>
/// El máximo por persona (E16, precisión 7): <see cref="Max"/> opciones, con los valores de la combinación más grande en
/// <see cref="MaxLabel"/> (<c>null</c> con solo filtros fijos), el tope de WhatsApp en <see cref="Limit"/> y cuántas personas
/// activas con <c>formrecords.create</c> no tienen cada dato. Sin nombres de personas.
/// </summary>
public sealed record FormCatalogOfferMaximumsResponse(int Max, string? MaxLabel, int Limit,
    IReadOnlyList<FormPersonDataMissingCount> PeopleWithoutData)
{
    public override string ToString() => nameof(FormCatalogOfferMaximumsResponse);
}

/// <summary>Cuántas personas activas que pueden responder no tienen un dato de un filtro según quien lo recibe (E16).</summary>
public sealed record FormPersonDataMissingCount(Guid PersonDataId, string Name, int Count)
{
    public override string ToString() => nameof(FormPersonDataMissingCount);
}

/// <summary>
/// Un filtro según quien lo recibe en la cuenta de las opciones (E16, precisión 7): la clave del campo de las opciones, el dato de la
/// persona y la fuente del dato, de la que tiene que ser la opción que la persona tiene guardada.
/// </summary>
public sealed record FormOfferRecipientField(string FieldKey, Guid PersonDataId, Guid SourceCatalogId)
{
    public override string ToString() => nameof(FormOfferRecipientField);
}

/// <summary>
/// Qué contar de una pregunta filtrada (E16, precisión 7): las opciones activas del catálogo que contienen <see cref="Match"/> (los
/// filtros fijos, <c>null</c> sin ellos) y, con <see cref="RecipientFields"/>, agrupadas por los valores de esos campos entre las
/// combinaciones que tienen las personas activas con <c>formrecords.create</c>.
/// </summary>
public sealed record FormOfferOptionCountQuery(Guid CatalogId, string? Match, IReadOnlyList<FormOfferRecipientField> RecipientFields)
{
    public override string ToString() => nameof(FormOfferOptionCountQuery);
}

/// <summary>
/// La cuenta de una pregunta filtrada (E16, precisión 7): sin campos según quien lo recibe, <see cref="Max"/> es la cantidad exacta de
/// opciones; con ellos, la de la combinación más grande, con los textos de sus opciones unidos con «, » en <see cref="MaxLabel"/>, y
/// cuántas personas no tienen cada dato (o tienen una opción que no es de su fuente), por la identidad del dato.
/// </summary>
public sealed record FormOfferOptionCounts(int Max, string? MaxLabel, IReadOnlyDictionary<Guid, int> PeopleWithoutData)
{
    public override string ToString() => nameof(FormOfferOptionCounts);
}

/// <summary>El motivo de un aviso al comprobar la publicación (E16): no frena la publicación.</summary>
public enum FormPublicationWarningCode
{
    MaxOptionsPerRecipient,
    NoOptionsForRecipients,
    PeopleWithoutData,
    NotForCustomers,
    RowsOverLimit,
    NoConnectedNumber,
}

/// <summary>
/// Un aviso de una pregunta al comprobar la publicación (E16): <see cref="Max"/> y <see cref="MaxLabel"/> con
/// <c>MaxOptionsPerRecipient</c> (solo si pasa <see cref="Limit"/>) y <c>NoOptionsForRecipients</c> (si da cero, 157), y
/// <see cref="People"/> y <see cref="DataName"/> con <c>PeopleWithoutData</c> («2 personas sin Zona»).
/// </summary>
public sealed record FormPublicationWarningResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? FieldId, FormPublicationWarningCode Code, int? Max, string? MaxLabel,
    int? Limit, int? People, string? DataName)
{
    public override string ToString() => nameof(FormPublicationWarningResponse);
}
