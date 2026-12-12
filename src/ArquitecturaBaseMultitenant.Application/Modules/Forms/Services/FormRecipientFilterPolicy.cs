using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Un filtro sin guardar ya decidido (B9): el filtro con su valor canónico, su campo «Filtro» y, si es según quien lo recibe, su dato.
/// </summary>
internal sealed record FormUnsavedRecipientFilter(FormRecipientFilter Filter, FormCatalogField Field, FormPersonDataActiveRow? Data)
{
    public override string ToString() => nameof(FormUnsavedRecipientFilter);
}

/// <summary>
/// Decide sobre los filtros por destinatario de las preguntas «De un catálogo» (E16, B7), sin escribir:
/// <list type="bullet">
/// <item>antes de la UoW, su forma: solo en una pregunta de elegir de un catálogo, uno por campo, el fijo con su valor y el según
/// quien lo recibe con su dato;</item>
/// <item>adentro, después de bloquear los catálogos de las preguntas, contra el catálogo y los datos de las personas: un campo activo
/// con papel «Filtro» (uno que no es a mano no tiene campos); el valor fijo leído con la cultura del pedido como el valor de un campo
/// (<see cref="FormCatalogFieldValuePolicy"/>) y, en uno «De un catálogo», una opción activa de su fuente, salvo la que el filtro
/// ya tenía guardada (precisión 4, lección 3); el según quien lo recibe, en un campo «De un catálogo» con un dato activo de la misma
/// fuente, y nunca en un formulario solo para clientes;</item>
/// <item>al leer, los nombres del campo, del dato y del valor, porque con solo <c>forms.read</c> no se llega a sus listas.</item>
/// </list>
/// </summary>
internal sealed class FormRecipientFilterPolicy(IFormCatalogReader catalogs, IFormPersonDataReader personData,
    FormCatalogFieldValuePolicy values, FormCatalogFieldOptionPolicy options)
{
    private static readonly IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>> NoFilters =
        new Dictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>();

    /// <summary>
    /// La forma de los filtros de cada pregunta, fuera de la UoW: <see cref="FormDraftErrors.RecipientFilterInvalid(int, int)"/> del
    /// primero que no sirve, o del primero de una pregunta que no elige de un catálogo.
    /// </summary>
    public static Error? CheckShape(IReadOnlyList<FormQuestionInput>? questions)
    {
        for (var index = 0; index < (questions?.Count ?? 0); index++)
        {
            var question = questions![index];
            if (question?.RecipientFilters is not { Count: > 0 } filters) continue;
            if (question.Type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice) || question.CatalogId is null)
                return DraftFilterError(index, 0, filters);
            if (FirstMisshapen(filters, allowAnswer: question.RowsOf is null) is { } filterIndex)
                return DraftFilterError(index, filterIndex, filters);
        }

        return null;
    }

    /// <summary>
    /// Los filtros de cada pregunta del pedido, en su orden (<c>null</c> en una sin filtros), decididos contra su catálogo y los datos
    /// de las personas. Va después de bloquear los catálogos de las preguntas y de validarlos. <paramref name="current"/> es el
    /// borrador guardado: el valor fijo que ya tenía un filtro de la misma pregunta se conserva aunque su opción esté dada de baja.
    /// </summary>
    public async Task<Result<IReadOnlyList<IReadOnlyList<FormRecipientFilter>?>>> DecideAsync(
        IReadOnlyList<FormQuestionInput>? questions, FormAudience audience, FormDraft? current, CancellationToken ct)
    {
        var decided = new IReadOnlyList<FormRecipientFilter>?[questions?.Count ?? 0];
        if (CheckShape(questions) is { } misshapen) return misshapen;

        var stored = (current?.Questions ?? []).ToDictionary(question => question.FieldId);
        var reads = new DecisionReads();
        for (var index = 0; index < decided.Length; index++)
        {
            if (index > 0) reads.RememberSource(questions![index - 1]);
            var question = questions![index];
            if (question?.RecipientFilters is not { Count: > 0 } filters) continue;
            if (audience == FormAudience.Customers && filters.Any(filter => filter.Mode == FormRecipientFilterMode.Answer))
                return FormDraftErrors.DependentListForCustomers(index);
            if (audience == FormAudience.Customers && filters.Any(filter => filter.Mode == FormRecipientFilterMode.Recipient))
                return FormDraftErrors.RecipientFilterForCustomers(index);

            var previous = question.FieldId is { } fieldId && stored.TryGetValue(fieldId, out var found) ? found.RecipientFilters : null;
            var questionIndex = index;
            var built = await DecideQuestionAsync(question.CatalogId!.Value, filters, previous, reads,
                filterIndex => DraftFilterError(questionIndex, filterIndex, filters), ct);
            if (built.IsFailure) return built.Error;
            decided[index] = built.Value;
        }

        if (reads.Options.Count > 0)
        {
            var accepted = await options.CheckAsync([.. reads.Options.Select(option => option.Value)], ct);
            for (var index = 0; index < accepted.Count; index++)
            {
                if (!accepted[index]) return reads.Options[index].Error;
            }
        }

        return Result.Success<IReadOnlyList<IReadOnlyList<FormRecipientFilter>?>>(decided);
    }

    /// <summary>
    /// La forma de los filtros sin guardar de la vista previa y del máximo (B9), fuera de toda lectura:
    /// <see cref="FormDraftErrors.RecipientFilterInvalid(int)"/> en <c>filters.{j}</c> del primero que no sirve.
    /// </summary>
    public static Error? CheckUnsavedShape(IReadOnlyList<FormRecipientFilterInput> filters) =>
        FirstMisshapen(filters, allowAnswer: false) is { } filterIndex ? FormDraftErrors.RecipientFilterInvalid(filterIndex) : null;

    /// <summary>
    /// Los filtros sin guardar de la vista previa y del máximo (B9) contra los campos del catálogo y los datos activos, como al guardar
    /// el borrador, con el campo y el dato de cada uno, y el error en <c>filters.{j}</c>. Sin la comprobación de que la opción de un
    /// valor fijo siga activa: una dada de baja sigue filtrando, como al mandar. Va después de <see cref="CheckUnsavedShape"/>.
    /// </summary>
    public async Task<Result<IReadOnlyList<FormUnsavedRecipientFilter>>> DecideUnsavedAsync(Guid catalogId,
        IReadOnlyList<FormRecipientFilterInput> filters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Count == 0) return Result.Success<IReadOnlyList<FormUnsavedRecipientFilter>>([]);
        var reads = new DecisionReads();
        var decided = await DecideQuestionAsync(catalogId, filters, previous: null, reads, FormDraftErrors.RecipientFilterInvalid, ct);
        if (decided.IsFailure) return decided.Error;
        var fields = reads.Fields[catalogId];
        return Result.Success<IReadOnlyList<FormUnsavedRecipientFilter>>([.. decided.Value.Select(filter => new FormUnsavedRecipientFilter(
            filter, fields[filter.FieldId], reads.Data?.FirstOrDefault(data => data.Id == filter.PersonDataId)))]);
    }

    /// <summary>
    /// Los filtros de cada pregunta con sus nombres, por la identidad de la pregunta: el del campo, el del dato y el texto del valor
    /// fijo en la cultura del pedido (el de su opción en uno «De un catálogo», también dada de baja). Sin filtros no lee nada.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>> DescribeAsync(
        IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct, IReadOnlyDictionary<Guid, FormCatalog>? newCatalogs = null)
    {
        ArgumentNullException.ThrowIfNull(questions);
        FormDraftQuestion[] filtered = [.. questions.Where(question => question.CatalogId is not null && question.RecipientFilters is { Count: > 0 })];
        if (filtered.Length == 0) return NoFilters;

        var fieldsByCatalog = new Dictionary<Guid, IReadOnlyDictionary<Guid, FormCatalogField>>();
        foreach (var catalogId in filtered.Select(question => question.CatalogId!.Value).Distinct())
            fieldsByCatalog[catalogId] = newCatalogs is not null && newCatalogs.TryGetValue(catalogId, out var created)
                ? created.ReadFields().ToDictionary(field => field.Id)
                : await FieldsAsync(catalogId, ct);
        var described = filtered.SelectMany(question => question.RecipientFilters!.Select(filter =>
            (Filter: filter, Field: fieldsByCatalog[question.CatalogId!.Value].GetValueOrDefault(filter.FieldId)))).ToArray();

        var dataNames = described.Any(item => item.Filter.Mode == FormRecipientFilterMode.Recipient)
            ? (await personData.ListActiveAsync(ct)).ToDictionary(data => data.Id, data => data.Name)
            : new Dictionary<Guid, string>();
        (FormCatalogField Field, string Value)[] fixedValues = [.. described
            .Where(item => item.Field is not null && item.Filter is { Mode: FormRecipientFilterMode.Fixed, Value: not null })
            .Select(item => (item.Field!, item.Filter.Value!))];
        var optionTexts = await OptionTextsAsync(fixedValues, ct);
        var culture = fixedValues.Length > 0 ? await values.CultureAsync(ct) : null;

        return filtered.ToDictionary(question => question.FieldId, question => (IReadOnlyList<FormRecipientFilterResponse>)
            [.. question.RecipientFilters!.Select(filter =>
            {
                var field = fieldsByCatalog[question.CatalogId!.Value].GetValueOrDefault(filter.FieldId);
                return new FormRecipientFilterResponse(filter.FieldId, field?.Name ?? string.Empty, filter.Mode, filter.PersonDataId,
                    filter.PersonDataId is { } dataId ? dataNames.GetValueOrDefault(dataId) : null, filter.Value,
                    field is null || filter.Value is null || culture is null ? null
                        : values.TextOf(field, StoredElement(field, filter.Value), culture, optionTexts.GetValueOrDefault),
                    filter.SourceFieldId);
            })]);
    }

    /// <summary>Los filtros de una pregunta contra los campos de su catálogo y los datos activos; las opciones se comprueban al final.</summary>
    private async Task<Result<IReadOnlyList<FormRecipientFilter>>> DecideQuestionAsync(Guid catalogId,
        IReadOnlyList<FormRecipientFilterInput> filters, IReadOnlyList<FormRecipientFilter>? previous, DecisionReads reads,
        Func<int, Error> invalid, CancellationToken ct)
    {
        if (!reads.Fields.TryGetValue(catalogId, out var fields))
        {
            fields = (await FieldsAsync(catalogId, ct)).Values
                .Where(field => field.IsActive && field.Role == FormCatalogFieldRole.Filter).ToDictionary(field => field.Id);
            reads.Fields[catalogId] = fields;
        }

        var built = new List<FormRecipientFilter>(filters.Count);
        for (var index = 0; index < filters.Count; index++)
        {
            var filter = filters[index];
            if (!fields.TryGetValue(filter.FieldId!.Value, out var field)) return invalid(index);
            if (filter.Mode == FormRecipientFilterMode.Answer)
            {
                var earlierFieldId = filter.SourceFieldId!.Value;
                if (field is not { Type: FormCatalogFieldType.Catalog, SourceCatalogId: { } sourceCatalog }
                    || reads.EarlierCatalogs.GetValueOrDefault(earlierFieldId) != sourceCatalog) return invalid(index);
                built.Add(FormRecipientFilter.Answer(field.Id, earlierFieldId));
                continue;
            }
            if (filter.Mode == FormRecipientFilterMode.Fixed)
            {
                var culture = reads.Culture ??= await values.CultureAsync(ct);
                if (CanonicalText(FormCatalogFieldValuePolicy.Read(field, filter.Value!, culture)) is not { } value)
                    return invalid(index);
                if (field.Type == FormCatalogFieldType.Catalog)
                {
                    if (field.SourceCatalogId is null) return invalid(index);
                    var kept = previous?.FirstOrDefault(old => old.FieldId == field.Id && old.Mode == FormRecipientFilterMode.Fixed)?.Value;
                    reads.Options.Add((new FormCatalogFieldOptionValue(field, Guid.Parse(value, CultureInfo.InvariantCulture),
                        Guid.TryParse(kept, CultureInfo.InvariantCulture, out var keptId) ? keptId : null), invalid(index)));
                }

                built.Add(FormRecipientFilter.Fixed(field.Id, value));
                continue;
            }

            reads.Data ??= await personData.ListActiveAsync(ct);
            var data = reads.Data.FirstOrDefault(candidate => candidate.Id == filter.PersonDataId);
            if (field.Type != FormCatalogFieldType.Catalog || field.SourceCatalogId is not { } source
                || data is not { Type: FormPersonDataType.Catalog } || data.CatalogId != source)
                return invalid(index);
            built.Add(FormRecipientFilter.Recipient(field.Id, data.Id));
        }

        return Result.Success<IReadOnlyList<FormRecipientFilter>>(built);
    }

    /// <summary>El primer filtro sin forma: sin campo o repetido, fijo sin valor o con uno largo, o según quien lo recibe sin dato.</summary>
    private static Error DraftFilterError(int questionIndex, int index, IReadOnlyList<FormRecipientFilterInput> filters) =>
        filters[index]?.Mode == FormRecipientFilterMode.Answer
            ? FormDraftErrors.DependentListInvalid(questionIndex, index)
            : FormDraftErrors.RecipientFilterInvalid(questionIndex, index);

    private static int? FirstMisshapen(IReadOnlyList<FormRecipientFilterInput> filters, bool allowAnswer)
    {
        var fields = new HashSet<Guid>();
        for (var index = 0; index < filters.Count; index++)
        {
            if (index >= FormRecipientFilterLimits.MaxFilters || filters[index] is not { FieldId: { } fieldId } filter
                || fieldId == Guid.Empty || !fields.Add(fieldId))
                return index;
            var shaped = filter.Mode switch
            {
                FormRecipientFilterMode.Fixed => filter.SourceFieldId is null && !string.IsNullOrWhiteSpace(filter.Value)
                    && filter.Value.Length <= FormsTextLimits.FieldTextLength,
                FormRecipientFilterMode.Recipient => filter.SourceFieldId is null && filter.PersonDataId is { } dataId && dataId != Guid.Empty,
                FormRecipientFilterMode.Answer => allowAnswer && filter.SourceFieldId is { } source && source != Guid.Empty
                    && filter.Value is null && filter.PersonDataId is null,
                _ => false,
            };
            if (!shaped) return index;
        }

        return null;
    }

    /// <summary>
    /// El valor canónico como lo guarda el filtro y lo compara la oferta con el valor de la opción: el texto, el número o la fecha
    /// canónicos, la identidad de la opción o <c>true</c> y <c>false</c>. <c>null</c> si no es de su tipo o queda vacío.
    /// </summary>
    private static string? CanonicalText(FormCatalogFieldValue read) => read.Canonical switch
    {
        { ValueKind: JsonValueKind.True } => "true",
        { ValueKind: JsonValueKind.False } => "false",
        { ValueKind: JsonValueKind.String } canonical when canonical.GetString() is { Length: > 0 and <= FormsTextLimits.FieldTextLength } text => text,
        _ => null,
    };

    /// <summary>El valor guardado de un filtro como lo lee el campo: sí o no como booleano, los demás como texto.</summary>
    private static JsonElement StoredElement(FormCatalogField field, string value) =>
        field.Type == FormCatalogFieldType.YesNo && bool.TryParse(value, out var yes)
            ? JsonSerializer.SerializeToElement(yes)
            : JsonSerializer.SerializeToElement(value);

    /// <summary>Todos los campos de un catálogo, también los quitados, por su identidad; ninguno si no es de la organización.</summary>
    private async Task<IReadOnlyDictionary<Guid, FormCatalogField>> FieldsAsync(Guid catalogId, CancellationToken ct) =>
        await catalogs.FindPresentationAsync(catalogId, ct) is { } row
            ? FormCatalogField.ListFromJson(row.FieldsJson).ToDictionary(field => field.Id)
            : new Dictionary<Guid, FormCatalogField>();

    /// <summary>El texto de cada opción nombrada por un valor fijo de un campo «De un catálogo», leídas de una vez por fuente.</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> OptionTextsAsync(IEnumerable<(FormCatalogField Field, string Value)> fixedValues,
        CancellationToken ct)
    {
        var texts = new Dictionary<Guid, string>();
        var bySource = fixedValues
            .Where(item => item.Field is { Type: FormCatalogFieldType.Catalog, SourceCatalogId: not null })
            .Select(item => (Source: item.Field.SourceCatalogId!.Value, Id: Guid.TryParse(item.Value, CultureInfo.InvariantCulture, out var id) ? id : Guid.Empty))
            .Where(item => item.Id != Guid.Empty)
            .GroupBy(item => item.Source, item => item.Id);
        foreach (var source in bySource)
        {
            foreach (var option in await catalogs.ListOptionsByIdsAsync(source.Key, [.. source.Distinct()], ct))
                texts[option.Id] = option.Text;
        }

        return texts;
    }

    /// <summary>Lo que se lee una vez por guardado: los campos de cada catálogo, los datos activos, la cultura y las opciones a comprobar.</summary>
    private sealed class DecisionReads
    {
        public Dictionary<Guid, Dictionary<Guid, FormCatalogField>> Fields { get; } = [];
        public IReadOnlyList<FormPersonDataActiveRow>? Data { get; set; }
        public DisplayFormatContext? Culture { get; set; }
        public List<(FormCatalogFieldOptionValue Value, Error Error)> Options { get; } = [];
        public Dictionary<Guid, Guid> EarlierCatalogs { get; } = [];

        public void RememberSource(FormQuestionInput? question)
        {
            if (question is { RowsOf: null, Type: FormQuestionType.Choice, CatalogId: { } catalog }
                && (question.FieldId ?? question.ClientFieldId) is { } fieldId)
                EarlierCatalogs.TryAdd(fieldId, catalog);
        }
    }
}
