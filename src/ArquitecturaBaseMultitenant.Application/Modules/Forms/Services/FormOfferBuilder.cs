using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Resultado de armar la oferta dinámica de las preguntas «De un catálogo» de una versión sellada para un destinatario (E14, §6b.2):
/// las opciones completas por pregunta (para guardar cifradas en la sesión), las cantidades por pregunta y los impedimentos (lo único
/// que ve el operador).
/// </summary>
internal sealed record FormOfferBuildResult(
    IReadOnlyDictionary<Guid, IReadOnlyList<StructuredOfferedOption>> Offers,
    IReadOnlyList<StructuredOptionCount> OptionCounts,
    IReadOnlyList<StructuredOfferProblem> Problems)
{
    public static FormOfferBuildResult Empty { get; } =
        new(new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(), [], []);

    public bool CanSend => Problems.Count == 0;

    public StructuredSendableForm ToSendableForm(StructuredFormVersion version) =>
        new(version, Offers, Problems);

    public Error? FirstError() => Problems.Count == 0 ? null : Problems[0].Code switch
    {
        FormOfferErrors.TooManyOptionsCode => FormOfferErrors.TooManyOptions,
        FormOfferErrors.TooFewOptionsCode => FormOfferErrors.TooFewOptions,
        FormOfferErrors.NoOptionsCode => FormOfferErrors.NoOptions,
        FormOfferErrors.CatalogUnavailableCode => FormOfferErrors.CatalogUnavailable,
        FormOfferErrors.PresentationInvalidCode => FormOfferErrors.PresentationInvalid,
        _ => FormOfferErrors.CatalogUnavailable,
    };

    public override string ToString() => nameof(FormOfferBuildResult);
}

/// <summary>
/// Prepara la oferta dinámica de las preguntas «De un catálogo» para un destinatario (E14, §6b.2), leyendo a lo sumo una fila más que el
/// tope (<c>201</c> en «elegir una», <c>21</c> en «elegir varias») para detectar desborde sin cargar el catálogo entero, y recortando los
/// nombres largos con <see cref="FormOptionTitle"/>.
/// </summary>
internal sealed class FormOfferBuilder(
    IFormCatalogReader catalogReader,
    FormCatalogPresentationBuilder presentations,
    FormCatalogFiltersPolicy filtersPolicy,
    FormCatalogFieldValuePolicy values,
    IMemberDirectoryReader memberDirectory,
    IStructuredContactSource contacts)
{
    public const int PreviewSampleLimit = 20;

    public async Task<FormOfferBuildResult> BuildAsync(StructuredFormVersion version, StructuredRecipient recipient,
        string? cultureName = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(recipient);

        var catalogQuestions = version.Questions.Where(question => question.CatalogId is not null).ToList();
        if (catalogQuestions.Count == 0) return FormOfferBuildResult.Empty;

        var catalogsById = await LoadCatalogsAsync(catalogQuestions, ct);
        var states = await filtersPolicy.DecideStatesAsync([.. catalogsById.Values], ct);

        var offers = new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(catalogQuestions.Count);
        var optionCounts = new List<StructuredOptionCount>(catalogQuestions.Count);
        var problems = new List<StructuredOfferProblem>();
        var presentationCache = new Dictionary<Guid, FormCatalogPresentationRow?>();
        DisplayFormatContext? culture = null;

        foreach (var question in catalogQuestions)
        {
            var catalogId = question.CatalogId!.Value;
            var maxOptions = MaxOptionsFor(question.Type);
            if (!catalogsById.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
            {
                RecordProblem(question, 0, FormOfferErrors.CatalogUnavailableCode, null, offers, optionCounts, problems);
                continue;
            }

            if (catalog.Source == FormCatalogSource.Manual)
            {
                culture = await BuildManualOfferAsync(question, catalog, maxOptions, cultureName, culture, presentationCache,
                    offers, optionCounts, problems, ct);
                continue;
            }

            await BuildFilteredOfferAsync(question, catalog, maxOptions, recipient,
                offers, optionCounts, problems, ct);
        }

        return new FormOfferBuildResult(offers, optionCounts, problems);
    }

    /// <summary>
    /// Las opciones de ejemplo en memoria para la vista oficial de una versión sellada (E14, §6.5 y B7): hasta 20 activas en orden por
    /// pregunta de catálogo, ninguna sin <c>formcatalogs.read</c>, y en miembros y contactos la lista que vería quien consulta.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>>> BuildPreviewSamplesAsync(
        StructuredFormVersion version,
        Guid? viewerUserId,
        bool canReadCatalogs,
        string? cultureName = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (!canReadCatalogs)
        {
            return new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>();
        }

        var catalogQuestions = version.Questions.Where(question => question.CatalogId is not null).ToList();
        if (catalogQuestions.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>();
        }

        var catalogsById = await LoadCatalogsAsync(catalogQuestions, ct);
        var states = await filtersPolicy.DecideStatesAsync([.. catalogsById.Values], ct);
        var samples = new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>(catalogQuestions.Count);
        var presentationCache = new Dictionary<Guid, FormCatalogPresentationRow?>();
        DisplayFormatContext? culture = null;

        foreach (var question in catalogQuestions)
        {
            var catalogId = question.CatalogId!.Value;
            if (!catalogsById.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
            {
                samples[question.FieldId] = [];
                continue;
            }

            if (catalog.Source == FormCatalogSource.Manual)
            {
                var (manualSamples, loadedCulture) = await BuildManualPreviewSamplesAsync(question, catalog, cultureName, culture,
                    presentationCache, ct);
                culture = loadedCulture;
                samples[question.FieldId] = manualSamples;
                continue;
            }

            samples[question.FieldId] = await BuildFilteredPreviewSamplesAsync(catalog, viewerUserId, ct);
        }

        return samples;
    }

    private async Task<(IReadOnlyList<StructuredSampleOption> Samples, DisplayFormatContext? Culture)> BuildManualPreviewSamplesAsync(
        StructuredFormQuestion question,
        FormCatalogStoredRow catalog,
        string? cultureName,
        DisplayFormatContext? culture,
        Dictionary<Guid, FormCatalogPresentationRow?> presentationCache,
        CancellationToken ct)
    {
        if (!presentationCache.TryGetValue(catalog.Id, out var storedPresentation))
        {
            storedPresentation = await catalogReader.FindPresentationAsync(catalog.Id, ct);
            presentationCache[catalog.Id] = storedPresentation;
        }

        if (storedPresentation is null) return ([], culture);

        var fields = FormCatalogField.ListFromJson(storedPresentation.FieldsJson);
        if (!TryResolveLayout(question.Presentation, storedPresentation.Presentation, fields, catalog.ValueType, out var layout))
        {
            return ([], culture);
        }

        string[] fieldKeys = [.. layout.Fields.Values.Select(field => field.Key).Distinct(StringComparer.Ordinal)];
        var batch = await catalogReader.ListActiveItemBatchAsync(catalog.Id, fieldKeys, afterPosition: null, take: PreviewSampleLimit, ct);
        if (batch.Count == 0) return ([], culture);

        culture ??= await values.CultureAsync(cultureName, ct);
        var built = await presentations.BuildAsync(layout, batch, culture, ct);
        IReadOnlyList<StructuredSampleOption> options =
        [
            .. built.Where(item => item.Issue is null)
                .Select(shown => new StructuredSampleOption(shown.Title, shown.Description.Length == 0 ? null : shown.Description)),
        ];
        return (options, culture);
    }

    private async Task<IReadOnlyList<StructuredSampleOption>> BuildFilteredPreviewSamplesAsync(
        FormCatalogStoredRow catalog,
        Guid? viewerUserId,
        CancellationToken ct)
    {
        var filters = catalog.Filters!;
        if (catalog.Source == FormCatalogSource.Members)
        {
            var list = await memberDirectory.ListAsync(
                FormCatalogPreviewBuilder.MembersQueryForRecipient(filters, PreviewSampleLimit, viewerUserId), ct);
            return
            [
                .. list.Rows.Take(PreviewSampleLimit).Select(row =>
                {
                    var formatted = FormCatalogPreviewBuilder.Option(row.Name, row.Details);
                    return new StructuredSampleOption(formatted.Text, formatted.Detail);
                }),
            ];
        }

        var page = await contacts.ListAsync(
            FormCatalogPreviewBuilder.ContactsQuery(filters, PreviewSampleLimit, recipientContactId: null), ct);
        var withTags = filters.Detail == ContactsCatalogSource.Tags;
        return
        [
            .. page.Contacts.Take(PreviewSampleLimit).Select(contact =>
            {
                var formatted = FormCatalogPreviewBuilder.Option(contact.Name, withTags ? contact.Tags : []);
                return new StructuredSampleOption(formatted.Text, formatted.Detail);
            }),
        ];
    }

    private static int MaxOptionsFor(StructuredQuestionType type) =>
        type == StructuredQuestionType.MultiChoice ? FormLimits.MaxMultiChoiceOptions : FormLimits.MaxCatalogChoiceOptions;

    private async Task<Dictionary<Guid, FormCatalogStoredRow>> LoadCatalogsAsync(
        List<StructuredFormQuestion> questions, CancellationToken ct)
    {
        var map = new Dictionary<Guid, FormCatalogStoredRow>();
        foreach (var catalogId in questions.Select(question => question.CatalogId!.Value).Distinct())
        {
            if (await catalogReader.FindAsync(catalogId, ct) is { } found) map[catalogId] = found;
        }

        return map;
    }

    private async Task<DisplayFormatContext?> BuildManualOfferAsync(
        StructuredFormQuestion question,
        FormCatalogStoredRow catalog,
        int maxOptions,
        string? cultureName,
        DisplayFormatContext? culture,
        Dictionary<Guid, FormCatalogPresentationRow?> presentationCache,
        Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>> offers,
        List<StructuredOptionCount> optionCounts,
        List<StructuredOfferProblem> problems,
        CancellationToken ct)
    {
        if (!presentationCache.TryGetValue(catalog.Id, out var storedPresentation))
        {
            storedPresentation = await catalogReader.FindPresentationAsync(catalog.Id, ct);
            presentationCache[catalog.Id] = storedPresentation;
        }

        if (storedPresentation is null)
        {
            RecordProblem(question, 0, FormOfferErrors.CatalogUnavailableCode, null, offers, optionCounts, problems);
            return culture;
        }

        var fields = FormCatalogField.ListFromJson(storedPresentation.FieldsJson);
        if (!TryResolveLayout(question.Presentation, storedPresentation.Presentation, fields, catalog.ValueType, out var layout))
        {
            RecordProblem(question, catalog.ActiveItems, FormOfferErrors.PresentationInvalidCode, null, offers, optionCounts, problems);
            return culture;
        }

        string[] fieldKeys = [.. layout.Fields.Values.Select(field => field.Key).Distinct(StringComparer.Ordinal)];
        var batch = await catalogReader.ListActiveItemBatchAsync(catalog.Id, fieldKeys, afterPosition: null, take: maxOptions + 1, ct);
        if (batch.Count > maxOptions)
        {
            RecordProblem(question, catalog.ActiveItems, FormOfferErrors.TooManyOptionsCode, null, offers, optionCounts, problems);
            return culture;
        }

        if (CheckCountProblem(question, batch.Count) is { } countProblem)
        {
            RecordProblem(question, batch.Count, countProblem.Code, countProblem.MinSelections, offers, optionCounts, problems);
            return culture;
        }

        culture ??= await values.CultureAsync(cultureName, ct);
        var built = await presentations.BuildAsync(layout, batch, culture, ct);
        if (built.Any(item => item.Issue is not null))
        {
            RecordProblem(question, batch.Count, FormOfferErrors.PresentationInvalidCode, null, offers, optionCounts, problems);
            return culture;
        }

        optionCounts.Add(new StructuredOptionCount(question.FieldId, question.Label, batch.Count));
        offers[question.FieldId] = [.. batch.Zip(built, (row, shown) => new StructuredOfferedOption(
            new StructuredCatalogItemRef(catalog.Id, row.Id),
            shown.Title,
            shown.Description.Length == 0 ? null : shown.Description,
            row.Code,
            row.Value))];
        return culture;
    }

    private async Task BuildFilteredOfferAsync(
        StructuredFormQuestion question,
        FormCatalogStoredRow catalog,
        int maxOptions,
        StructuredRecipient recipient,
        Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>> offers,
        List<StructuredOptionCount> optionCounts,
        List<StructuredOfferProblem> problems,
        CancellationToken ct)
    {
        var filters = catalog.Filters!;
        List<StructuredOfferedOption> resolved;
        int total;
        bool exceedsLimit;

        if (catalog.Source == FormCatalogSource.Members)
        {
            var excludedUser = recipient.Kind == StructuredRecipientKind.Member ? recipient.UserId : null;
            var list = await memberDirectory.ListAsync(
                FormCatalogPreviewBuilder.MembersQueryForRecipient(filters, maxOptions, excludedUser), ct);
            total = list.Total;
            exceedsLimit = list.ExceedsLimit;
            resolved = [.. list.Rows.Select(row => ToFilteredOption(catalog.Id, row.MemberId, row.Name, row.Details))];
        }
        else
        {
            var excludedContact = recipient.Kind == StructuredRecipientKind.Contact ? recipient.ContactId : null;
            var page = await contacts.ListAsync(
                FormCatalogPreviewBuilder.ContactsQuery(filters, maxOptions, excludedContact), ct);
            var withTags = filters.Detail == ContactsCatalogSource.Tags;
            total = page.Total;
            exceedsLimit = page.ExceedsLimit;
            resolved = [.. page.Contacts.Select(contact =>
                ToFilteredOption(catalog.Id, contact.Id, contact.Name, withTags ? contact.Tags : []))];
        }

        if (exceedsLimit)
        {
            RecordProblem(question, total, FormOfferErrors.TooManyOptionsCode, null, offers, optionCounts, problems);
            return;
        }

        if (CheckCountProblem(question, resolved.Count) is { } countProblem)
        {
            RecordProblem(question, resolved.Count, countProblem.Code, countProblem.MinSelections, offers, optionCounts, problems);
            return;
        }

        optionCounts.Add(new StructuredOptionCount(question.FieldId, question.Label, resolved.Count));
        offers[question.FieldId] = resolved;
    }

    private static StructuredOfferedOption ToFilteredOption(Guid catalogId, Guid itemId, string name, IReadOnlyList<string> details)
    {
        var formatted = FormCatalogPreviewBuilder.Option(name, details);
        return new StructuredOfferedOption(new StructuredCatalogItemRef(catalogId, itemId), formatted.Text, formatted.Detail);
    }

    internal static bool TryResolveLayout(StructuredOptionPresentation? ownPresentation, string catalogPresentationJson,
        IReadOnlyList<FormCatalogField> fields, FormCatalogValueType valueType, out FormCatalogPresentationLayout layout)
    {
        if (ownPresentation is null)
        {
            layout = FormCatalogPresentationBuilder.Layout(FormCatalogPresentation.FromJson(catalogPresentationJson), fields, valueType);
            return true;
        }

        layout = default!;
        var activeById = fields.Where(field => field.IsActive).ToDictionary(field => field.Id);
        if (!ArePlacesValidForCatalog(ownPresentation.Title, activeById, valueType, allowEmpty: false)
            || !ArePlacesValidForCatalog(ownPresentation.Description, activeById, valueType, allowEmpty: true))
        {
            return false;
        }

        layout = FormCatalogPresentationBuilder.Layout(
            new FormCatalogPresentation(ownPresentation.Title, ownPresentation.Description), fields, valueType);
        return true;
    }

    private static bool ArePlacesValidForCatalog(IReadOnlyList<string>? places, Dictionary<Guid, FormCatalogField> activeById,
        FormCatalogValueType valueType, bool allowEmpty)
    {
        if (places is null || (!allowEmpty && places.Count == 0) || places.Count > FormCatalogLimits.MaxPresentationPlaces)
            return false;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var place in places)
        {
            var valid = place switch
            {
                FormCatalogPresentation.Text or FormCatalogPresentation.Code or FormCatalogPresentation.Detail => true,
                FormCatalogPresentation.Value => valueType != FormCatalogValueType.Text,
                _ => FormCatalogPresentation.FieldIdOf(place) is { } id && activeById.ContainsKey(id),
            };
            if (!valid || !seen.Add(place)) return false;
        }

        return true;
    }

    private static (string Code, int? MinSelections)? CheckCountProblem(StructuredFormQuestion question, int count)
    {
        if (count == 0)
        {
            return question.Required ? (FormOfferErrors.NoOptionsCode, null) : null;
        }

        if (question.Type == StructuredQuestionType.MultiChoice && question.MinSelections is { } min && count < min)
        {
            return (FormOfferErrors.TooFewOptionsCode, min);
        }

        return null;
    }

    private static void RecordProblem(
        StructuredFormQuestion question,
        int count,
        string code,
        int? minSelections,
        Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>> offers,
        List<StructuredOptionCount> optionCounts,
        List<StructuredOfferProblem> problems)
    {
        optionCounts.Add(new StructuredOptionCount(question.FieldId, question.Label, count));
        problems.Add(new StructuredOfferProblem(question.FieldId, question.Label, code, minSelections));
        offers[question.FieldId] = [];
    }
}
