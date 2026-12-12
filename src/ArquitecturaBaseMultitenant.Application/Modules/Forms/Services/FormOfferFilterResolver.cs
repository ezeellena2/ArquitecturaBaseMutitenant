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

/// <summary>
/// Los filtros de una pregunta al publicar (E16, B10): la posición del primero que dejó de funcionar (<see cref="BrokenIndex"/>) o, si
/// todos funcionan, el <see cref="Match"/> de los fijos y, por cada filtro según quien lo recibe, su campo para la cuenta de las
/// opciones (precisión 7) con su dato.
/// </summary>
internal sealed record FormOfferFilterCheck(int? BrokenIndex, string? Match,
    IReadOnlyList<(FormOfferRecipientField Field, FormPersonDataActiveRow Data)> Recipients)
{
    public override string ToString() => nameof(FormOfferFilterCheck);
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
internal sealed partial class FormOfferFilterResolver(IFormCatalogReader catalogs, IFormPersonDataReader personData)
{
    /// <summary>
    /// La persona de ejemplo de «Como si lo recibiera» (B9): un miembro sin cuenta que buscar, con sus valores ya leídos por su
    /// membresía en <see cref="FormOfferFilterReads.RecipientValues"/>.
    /// </summary>
    public static StructuredRecipient SampleRecipient { get; } = new(StructuredRecipientKind.Member, null, null);

    /// <summary>Precarga las opciones de los datos usados por una carga web sin una lectura por fuente de cada dato.</summary>
    public async Task PreloadEntryRecipientOptionsAsync(IEnumerable<StructuredFormQuestion> questions, StructuredRecipient recipient,
        FormOfferFilterReads reads, CancellationToken ct)
    {
        if (recipient.Kind != StructuredRecipientKind.Member || recipient.UserId is not { } userId) return;
        var dataIds = questions.SelectMany(question => question.Filters ?? []).Select(filter => filter.RecipientAttributeId)
            .OfType<Guid>().ToHashSet();
        if (dataIds.Count == 0) return;

        reads.Data = await personData.ListActiveAsync(ct);
        reads.RecipientValues = await personData.ListRecipientValuesAsync(userId, ct);
        var wanted = reads.Data.Where(data => dataIds.Contains(data.Id) && data.CatalogId is not null)
            .Select(data => (Source: data.CatalogId!.Value, Option: StoredRecipientOption(data.Id, reads)))
            .Where(match => match.Option is not null).Select(match => (match.Source, Option: match.Option!.Value)).Distinct().ToArray();
        var rows = await catalogs.ListOptionTextsByIdsAsync([.. wanted.Select(pair => pair.Source).Distinct()],
            [.. wanted.Select(pair => pair.Option).Distinct()], ct);
        var existing = rows.Select(row => (row.CatalogId, row.Id)).ToHashSet();
        foreach (var pair in wanted) reads.SourceOptions[pair] = existing.Contains(pair);
    }

    /// <summary>
    /// Los filtros de <paramref name="question"/> sobre los campos guardados de su catálogo (<paramref name="presentation"/>, <c>null</c>
    /// si no es a mano o ya no está), para <paramref name="recipient"/> o, sin él, para la vista oficial.
    /// </summary>
    public async Task<FormOfferFilterOutcome> ResolveAsync(StructuredFormQuestion question, Guid catalogId,
        FormCatalogPresentationRow? presentation, StructuredRecipient? recipient, FormOfferFilterReads reads, CancellationToken ct,
        Guid? answer = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(reads);
        if (question.Filters is not { Count: > 0 } filters) return FormOfferFilterOutcome.Unfiltered;
        if (presentation is null) return FormOfferFilterOutcome.Unavailable;

        var walked = await WalkAsync(filters, FilterFields(catalogId, presentation, reads), withRecipient: recipient is not null, reads, ct, answer);
        if (walked.BrokenIndex is not null) return FormOfferFilterOutcome.Unavailable;
        var match = walked.Match;
        if (walked.ByRecipient.Count > 0)
        {
            if (recipient!.Kind != StructuredRecipientKind.Member) return FormOfferFilterOutcome.NotForCustomers;
            reads.RecipientValues ??= recipient.UserId is { } userId
                ? await personData.ListRecipientValuesAsync(userId, ct)
                : new Dictionary<Guid, string>();
            foreach (var (field, data) in walked.ByRecipient)
            {
                if (await RecipientOptionAsync(data, reads, ct) is not { } optionId) return FormOfferFilterOutcome.Missing(data.Name);
                match[field.Key] = JsonSerializer.SerializeToElement(optionId.ToString("D"));
            }
        }

        return match.Count == 0 ? FormOfferFilterOutcome.Unfiltered : new FormOfferFilterOutcome(JsonSerializer.Serialize(match), null, null);
    }

    /// <summary>
    /// Al publicar (B10): todos los filtros de la pregunta sobre los campos guardados de su catálogo a mano, también los según quien lo
    /// recibe, con los mismos criterios que al mandar. Dice cuál es el primero que dejó de funcionar o, si funcionan, el <c>Match</c>
    /// de los fijos y los campos según quien lo recibe para contar las opciones.
    /// </summary>
    public async Task<FormOfferFilterCheck> CheckForPublicationAsync(IReadOnlyList<StructuredOptionFilter> filters, Guid catalogId,
        FormCatalogPresentationRow presentation, FormOfferFilterReads reads, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reads);
        var walked = await WalkAsync(filters, FilterFields(catalogId, presentation, reads), withRecipient: true, reads, ct,
            allowUnboundAnswer: true);
        if (walked.BrokenIndex is { } broken) return new FormOfferFilterCheck(broken, null, []);
        return new FormOfferFilterCheck(null, walked.Match.Count == 0 ? null : JsonSerializer.Serialize(walked.Match),
            [.. walked.ByRecipient.Select(item => (new FormOfferRecipientField(item.Field.Key, item.Data.Id, item.Data.CatalogId!.Value), item.Data))]);
    }

    /// <summary>
    /// Recorre los filtros en su orden: los fijos van al <c>Match</c> y los según quien lo recibe (solo con
    /// <paramref name="withRecipient"/>) quedan con su campo y su dato. Se corta en el primero que dejó de funcionar.
    /// </summary>
    private async Task<WalkedFilters> WalkAsync(IReadOnlyList<StructuredOptionFilter> filters,
        IReadOnlyDictionary<Guid, FormCatalogField> fields, bool withRecipient, FormOfferFilterReads reads, CancellationToken ct,
        Guid? answer = null, bool allowUnboundAnswer = false)
    {
        var walked = new WalkedFilters(null, new Dictionary<string, JsonElement>(StringComparer.Ordinal), []);
        for (var index = 0; index < filters.Count; index++)
        {
            var filter = filters[index];
            if (filter.RecipientAttributeId is not null && !withRecipient) continue;
            if (!fields.TryGetValue(filter.FieldId, out var field)) return walked with { BrokenIndex = index };
            if (allowUnboundAnswer && filter.SourceFieldId is not null && field.Type == FormCatalogFieldType.Catalog) continue;
            if (filter.RecipientAttributeId is { } dataId)
            {
                reads.Data ??= await personData.ListActiveAsync(ct);
                if (filter.Value is not null || RecipientData(field, dataId, reads.Data) is not { } data) return walked with { BrokenIndex = index };
                walked.ByRecipient.Add((field, data));
            }
            else if (LiteralValue(field, filter, answer) is not { } value || !walked.Match.TryAdd(field.Key, value))
            {
                return walked with { BrokenIndex = index };
            }
        }

        return walked;
    }

    private sealed record WalkedFilters(int? BrokenIndex, Dictionary<string, JsonElement> Match,
        List<(FormCatalogField Field, FormPersonDataActiveRow Data)> ByRecipient);

    private static JsonElement? LiteralValue(FormCatalogField field, StructuredOptionFilter filter, Guid? answer)
    {
        if (filter.SourceFieldId is null) return FixedValue(field, filter.Value);
        return field.Type == FormCatalogFieldType.Catalog && answer is { } selected
            ? JsonSerializer.SerializeToElement(selected.ToString("D"))
            : null;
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
        if (StoredRecipientOption(data.Id, reads) is not { } optionId) return null;

        var source = data.CatalogId!.Value;
        if (!reads.SourceOptions.TryGetValue((source, optionId), out var isOfSource))
        {
            isOfSource = (await catalogs.ListOptionsByIdsAsync(source, [optionId], ct)).Count > 0;
            reads.SourceOptions[(source, optionId)] = isOfSource;
        }

        return isOfSource ? optionId : null;
    }

    private static Guid? StoredRecipientOption(Guid dataId, FormOfferFilterReads reads) =>
        reads.RecipientValues!.TryGetValue(dataId, out var stored)
        && Guid.TryParse(stored, CultureInfo.InvariantCulture, out var optionId) && optionId != Guid.Empty ? optionId : null;
}
