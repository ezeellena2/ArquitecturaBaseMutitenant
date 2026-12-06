using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lo que deciden los filtros por destinatario de una pregunta (E16, B8): <see cref="Match"/>, el objeto JSON que tienen que contener
/// los campos de cada opción (<c>FieldValuesJson @&gt;</c>), o el impedimento (<see cref="ProblemCode"/>), con el nombre del dato que
/// falta en <c>RecipientDataMissing</c>. Sin filtros, los dos son <c>null</c>.
/// </summary>
internal sealed record FormOfferFilterOutcome(string? Match, string? ProblemCode, string? DataName)
{
    public static FormOfferFilterOutcome Unfiltered { get; } = new(null, null, null);

    public static FormOfferFilterOutcome Unavailable { get; } = new(null, FormOfferErrors.FilterUnavailableCode, null);

    public static FormOfferFilterOutcome NotForCustomers { get; } = new(null, FormOfferErrors.NotForCustomersCode, null);

    public static FormOfferFilterOutcome Missing(string dataName) => new(null, FormOfferErrors.RecipientDataMissingCode, dataName);

    public override string ToString() => nameof(FormOfferFilterOutcome);
}

/// <summary>Lo que se lee una vez por armado de ofertas: los campos «Filtro» de cada catálogo, los datos activos y lo de quien lo recibe.</summary>
internal sealed class FormOfferFilterReads
{
    public Dictionary<Guid, IReadOnlyDictionary<Guid, FormCatalogField>> Fields { get; } = [];
    public IReadOnlyList<FormPersonDataActiveRow>? Data { get; set; }
    public IReadOnlyDictionary<Guid, string>? RecipientValues { get; set; }
    public Dictionary<(Guid Source, Guid Option), bool> SourceOptions { get; } = [];
}

/// <summary>
/// Resuelve los filtros por destinatario de una pregunta «De un catálogo» sellada (E16, B8), sin escribir:
/// <list type="bullet">
/// <item>cada filtro tiene que seguir funcionando: un campo activo con papel «Filtro» del catálogo a mano; el fijo, con un valor de su
/// tipo; el según quien lo recibe, en un campo «De un catálogo» con un dato activo de tipo catálogo y la misma fuente. Si no, el filtro
/// dejó de funcionar y frena el envío: nunca se retira ni se manda la lista entera;</item>
/// <item>un cliente no tiene datos (42): con un filtro según quien lo recibe no se le manda, y con solo filtros fijos sí;</item>
/// <item>de un empleado se lee el miembro real, por su cuenta en la organización. A quien no tiene el dato, o tiene una opción que ya
/// no es de la fuente actual del dato, no se le manda, y se dice cuál le falta. Una opción dada de baja de la fuente sigue filtrando.</item>
/// </list>
/// Sin destinatario es la vista oficial (176): solo los filtros fijos, sin los según quien lo recibe.
/// </summary>
internal sealed class FormOfferFilterResolver(IFormCatalogReader catalogs, IFormPersonDataReader personData)
{
    /// <summary>
    /// La persona de ejemplo de «Como si lo recibiera» (B9): un miembro sin cuenta que buscar, con sus valores ya leídos por su
    /// membresía en <see cref="FormOfferFilterReads.RecipientValues"/>.
    /// </summary>
    public static StructuredRecipient SampleRecipient { get; } = new(StructuredRecipientKind.Member, null, null);

    /// <summary>
    /// Los filtros de <paramref name="question"/> sobre los campos guardados de su catálogo (<paramref name="presentation"/>, <c>null</c>
    /// si no es a mano o ya no está), para <paramref name="recipient"/> o, sin él, para la vista oficial.
    /// </summary>
    public async Task<FormOfferFilterOutcome> ResolveAsync(StructuredFormQuestion question, Guid catalogId,
        FormCatalogPresentationRow? presentation, StructuredRecipient? recipient, FormOfferFilterReads reads, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(reads);
        if (question.Filters is not { Count: > 0 } filters) return FormOfferFilterOutcome.Unfiltered;
        if (presentation is null) return FormOfferFilterOutcome.Unavailable;

        var fields = FilterFields(catalogId, presentation, reads);
        var match = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var byRecipient = new List<(FormCatalogField Field, FormPersonDataActiveRow Data)>();
        foreach (var filter in filters)
        {
            if (filter.RecipientAttributeId is not null && recipient is null) continue;
            if (!fields.TryGetValue(filter.FieldId, out var field)) return FormOfferFilterOutcome.Unavailable;
            if (filter.RecipientAttributeId is { } dataId)
            {
                reads.Data ??= await personData.ListActiveAsync(ct);
                if (filter.Value is not null || RecipientData(field, dataId, reads.Data) is not { } data) return FormOfferFilterOutcome.Unavailable;
                byRecipient.Add((field, data));
            }
            else if (FixedValue(field, filter.Value) is not { } value || !match.TryAdd(field.Key, value))
            {
                return FormOfferFilterOutcome.Unavailable;
            }
        }

        if (byRecipient.Count > 0)
        {
            if (recipient!.Kind != StructuredRecipientKind.Member) return FormOfferFilterOutcome.NotForCustomers;
            reads.RecipientValues ??= recipient.UserId is { } userId
                ? await personData.FindRecipientValuesAsync(userId, ct)
                : new Dictionary<Guid, string>();
            foreach (var (field, data) in byRecipient)
            {
                if (await RecipientOptionAsync(data, reads, ct) is not { } optionId) return FormOfferFilterOutcome.Missing(data.Name);
                match[field.Key] = JsonSerializer.SerializeToElement(optionId.ToString("D"));
            }
        }

        return match.Count == 0 ? FormOfferFilterOutcome.Unfiltered : new FormOfferFilterOutcome(JsonSerializer.Serialize(match), null, null);
    }

    /// <summary>Los campos activos con papel «Filtro» del catálogo, por su identidad, leídos una vez por armado.</summary>
    private static IReadOnlyDictionary<Guid, FormCatalogField> FilterFields(Guid catalogId, FormCatalogPresentationRow presentation,
        FormOfferFilterReads reads)
    {
        if (!reads.Fields.TryGetValue(catalogId, out var fields))
        {
            fields = FormCatalogField.ListFromJson(presentation.FieldsJson)
                .Where(field => field.IsActive && field.Role == FormCatalogFieldRole.Filter)
                .ToDictionary(field => field.Id);
            reads.Fields[catalogId] = fields;
        }

        return fields;
    }

    /// <summary>El dato activo de tipo catálogo con la misma fuente que el campo «De un catálogo»; <c>null</c> si ya no sirve.</summary>
    private static FormPersonDataActiveRow? RecipientData(FormCatalogField field, Guid dataId, IReadOnlyList<FormPersonDataActiveRow> active) =>
        field is { Type: FormCatalogFieldType.Catalog, SourceCatalogId: { } source }
        && active.FirstOrDefault(data => data.Id == dataId) is { Type: FormPersonDataType.Catalog } data && data.CatalogId == source
            ? data
            : null;

    /// <summary>
    /// El valor fijo como lo guardan los campos de las opciones: sí o no como booleano, la identidad de la opción en «D» y los demás
    /// como texto canónico (B7). <c>null</c> si no es de su tipo.
    /// </summary>
    private static JsonElement? FixedValue(FormCatalogField field, string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return field.Type switch
        {
            FormCatalogFieldType.YesNo => bool.TryParse(value, out var yes) ? JsonSerializer.SerializeToElement(yes) : null,
            FormCatalogFieldType.Catalog => Guid.TryParse(value, CultureInfo.InvariantCulture, out var id) && id != Guid.Empty
                ? JsonSerializer.SerializeToElement(id.ToString("D"))
                : null,
            _ => JsonSerializer.SerializeToElement(value),
        };
    }

    /// <summary>
    /// La opción que tiene guardada quien lo recibe en el dato, si es de la fuente actual del dato (activa o dada de baja); <c>null</c>
    /// si no tiene el dato o la opción ya no es de esa fuente.
    /// </summary>
    private async Task<Guid?> RecipientOptionAsync(FormPersonDataActiveRow data, FormOfferFilterReads reads, CancellationToken ct)
    {
        if (!reads.RecipientValues!.TryGetValue(data.Id, out var stored)
            || !Guid.TryParse(stored, CultureInfo.InvariantCulture, out var optionId) || optionId == Guid.Empty)
            return null;

        var source = data.CatalogId!.Value;
        if (!reads.SourceOptions.TryGetValue((source, optionId), out var isOfSource))
        {
            isOfSource = (await catalogs.ListOptionsByIdsAsync(source, [optionId], ct)).Count > 0;
            reads.SourceOptions[(source, optionId)] = isOfSource;
        }

        return isOfSource ? optionId : null;
    }
}
