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
/// Qué opciones de ejemplo de los catálogos ve quien abre la vista oficial (E14, §6.5, con las reglas de las vistas previas de la
/// E12): ninguna sin <c>formcatalogs.read</c>; las de contactos piden además ver a los clientes; las de miembros, <c>users.read</c> o
/// <c>formcatalogs.manage</c>, y sin <c>users.read</c> llegan sin empresas ni roles (KAN-158 y KAN-159).
/// </summary>
internal sealed record FormPreviewSampleAccess(bool Catalogs, bool Contacts, bool Members, bool MemberDetails)
{
    public static FormPreviewSampleAccess None { get; } = new(false, false, false, false);

    public static FormPreviewSampleAccess Everything { get; } = new(true, true, true, true);
}

/// <summary>
/// Prepara la oferta dinámica de las preguntas «De un catálogo» para un destinatario (E14, §6b.2), leyendo a lo sumo una fila más que el
/// tope (<c>201</c> en «elegir una», <c>21</c> en «elegir varias») para detectar desborde sin cargar el catálogo entero, y recortando los
/// nombres largos con <see cref="FormOptionTitle"/>. En una página de varios formularios, cada catálogo se lee, se decide y se formatea
/// una sola vez, aunque lo usen muchas preguntas.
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
        return (await BuildManyAsync([version], recipient, cultureName, ct))[0];
    }

    /// <summary>
    /// Las ofertas de varias versiones para el mismo destinatario, en el mismo orden, como la página de «Mandar formulario» (§6.6):
    /// cada catálogo se lee una vez, y cada lista de opciones se arma una vez por tope y presentación, aunque la usen muchos formularios.
    /// </summary>
    public async Task<IReadOnlyList<FormOfferBuildResult>> BuildManyAsync(IReadOnlyList<StructuredFormVersion> versions,
        StructuredRecipient recipient, string? cultureName = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(recipient);

        var catalogQuestions = versions.SelectMany(version => version.Questions).Where(question => question.CatalogId is not null).ToList();
        if (catalogQuestions.Count == 0) return [.. versions.Select(_ => FormOfferBuildResult.Empty)];

        var catalogsById = await LoadCatalogsAsync(catalogQuestions, ct);
        var states = await filtersPolicy.DecideStatesAsync([.. catalogsById.Values], ct);
        var scope = new OfferScope(cultureName);
        var results = new List<FormOfferBuildResult>(versions.Count);
        foreach (var version in versions)
        {
            results.Add(await BuildForVersionAsync(version, recipient, catalogsById, states, scope, ct));
        }

        return results;
    }

    private async Task<FormOfferBuildResult> BuildForVersionAsync(
        StructuredFormVersion version,
        StructuredRecipient recipient,
        Dictionary<Guid, FormCatalogStoredRow> catalogsById,
        IReadOnlyDictionary<Guid, FormCatalogFilterState> states,
        OfferScope scope,
        CancellationToken ct)
    {
        var catalogQuestions = version.Questions.Where(question => question.CatalogId is not null).ToList();
        if (catalogQuestions.Count == 0) return FormOfferBuildResult.Empty;

        var built = new OfferParts(catalogQuestions.Count);
        foreach (var question in catalogQuestions)
        {
            var catalogId = question.CatalogId!.Value;
            var maxOptions = MaxOptionsFor(question.Type);
            if (!catalogsById.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
            {
                built.Problem(question, 0, FormOfferErrors.CatalogUnavailableCode, null);
                continue;
            }

            if (catalog.Source == FormCatalogSource.Manual)
            {
                await BuildManualOfferAsync(question, catalog, maxOptions, scope, built, ct);
                continue;
            }

            await BuildFilteredOfferAsync(question, catalog, maxOptions, recipient, scope, built, ct);
        }

        return new FormOfferBuildResult(built.Offers, built.OptionCounts, built.Problems);
    }

    /// <summary>
    /// Las opciones de ejemplo en memoria para la vista oficial de una versión sellada (E14, §6.5 y B7): hasta 20 activas en orden por
    /// pregunta de catálogo, y en miembros y contactos la lista que vería quien consulta, con lo que <paramref name="access"/> le deja ver.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>>> BuildPreviewSamplesAsync(
        StructuredFormVersion version,
        Guid? viewerUserId,
        FormPreviewSampleAccess access,
        string? cultureName = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(access);
        if (!access.Catalogs)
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
        var scope = new OfferScope(cultureName);

        foreach (var question in catalogQuestions)
        {
            var catalogId = question.CatalogId!.Value;
            if (!catalogsById.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
            {
                samples[question.FieldId] = [];
                continue;
            }

            samples[question.FieldId] = catalog.Source == FormCatalogSource.Manual
                ? await BuildManualPreviewSamplesAsync(question, catalog, scope, ct)
                : await BuildFilteredPreviewSamplesAsync(catalog, viewerUserId, access, ct);
        }

        return samples;
    }

    private async Task<IReadOnlyList<StructuredSampleOption>> BuildManualPreviewSamplesAsync(
        StructuredFormQuestion question,
        FormCatalogStoredRow catalog,
        OfferScope scope,
        CancellationToken ct)
    {
        var storedPresentation = await PresentationAsync(catalog.Id, scope, ct);
        if (storedPresentation is null) return [];

        var fields = FormCatalogField.ListFromJson(storedPresentation.FieldsJson);
        if (!TryResolveLayout(question.Presentation, storedPresentation.Presentation, fields, catalog.ValueType, out var layout))
        {
            return [];
        }

        string[] fieldKeys = [.. layout.Fields.Values.Select(field => field.Key).Distinct(StringComparer.Ordinal)];
        var batch = await catalogReader.ListActiveItemBatchAsync(catalog.Id, fieldKeys, afterPosition: null, take: PreviewSampleLimit, ct);
        if (batch.Count == 0) return [];

        var built = await presentations.BuildAsync(layout, batch, await CultureAsync(scope, ct), ct);
        return
        [
            .. built.Where(item => item.Issue is null)
                .Select(shown => new StructuredSampleOption(shown.Title, shown.Description.Length == 0 ? null : shown.Description)),
        ];
    }

    private async Task<IReadOnlyList<StructuredSampleOption>> BuildFilteredPreviewSamplesAsync(
        FormCatalogStoredRow catalog,
        Guid? viewerUserId,
        FormPreviewSampleAccess access,
        CancellationToken ct)
    {
        var filters = catalog.Filters!;
        if (catalog.Source == FormCatalogSource.Members)
        {
            if (!access.Members) return [];
            var list = await memberDirectory.ListAsync(
                FormCatalogPreviewBuilder.MembersQueryForRecipient(filters, PreviewSampleLimit, viewerUserId), ct);
            return
            [
                .. list.Rows.Take(PreviewSampleLimit).Select(row =>
                {
                    var formatted = FormCatalogPreviewBuilder.Option(row.Name, access.MemberDetails ? row.Details : []);
                    return new StructuredSampleOption(formatted.Text, formatted.Detail);
                }),
            ];
        }

        if (!access.Contacts) return [];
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

    private async Task<FormCatalogPresentationRow?> PresentationAsync(Guid catalogId, OfferScope scope, CancellationToken ct)
    {
        if (!scope.Presentations.TryGetValue(catalogId, out var storedPresentation))
        {
            storedPresentation = await catalogReader.FindPresentationAsync(catalogId, ct);
            scope.Presentations[catalogId] = storedPresentation;
        }

        return storedPresentation;
    }

    private async Task<DisplayFormatContext> CultureAsync(OfferScope scope, CancellationToken ct) =>
        scope.Culture ??= await values.CultureAsync(scope.CultureName, ct);

    private async Task BuildManualOfferAsync(
        StructuredFormQuestion question,
        FormCatalogStoredRow catalog,
        int maxOptions,
        OfferScope scope,
        OfferParts built,
        CancellationToken ct)
    {
        var key = (catalog.Id, maxOptions, PresentationKey(question.Presentation));
        if (!scope.ManualReads.TryGetValue(key, out var read))
        {
            read = await ReadManualAsync(question.Presentation, catalog, maxOptions, scope, ct);
            scope.ManualReads[key] = read;
        }

        if (read.Problem is { } problem)
        {
            built.Problem(question, problem.Count, problem.Code, null);
            return;
        }

        if (CheckCountProblem(question, read.Rows.Count) is { } countProblem)
        {
            built.Problem(question, read.Rows.Count, countProblem.Code, countProblem.MinSelections);
            return;
        }

        if (!read.IsFormatted)
        {
            var shown = await presentations.BuildAsync(read.Layout!, read.Rows, await CultureAsync(scope, ct), ct);
            read.Options = shown.Any(item => item.Issue is not null)
                ? null
                : [.. read.Rows.Zip(shown, (row, item) => new StructuredOfferedOption(
                    new StructuredCatalogItemRef(catalog.Id, row.Id),
                    item.Title,
                    item.Description.Length == 0 ? null : item.Description,
                    row.Code,
                    row.Value))];
            read.IsFormatted = true;
        }

        if (read.Options is null)
        {
            built.Problem(question, read.Rows.Count, FormOfferErrors.PresentationInvalidCode, null);
            return;
        }

        built.Offer(question, read.Options);
    }

    private async Task<ManualRead> ReadManualAsync(StructuredOptionPresentation? ownPresentation, FormCatalogStoredRow catalog,
        int maxOptions, OfferScope scope, CancellationToken ct)
    {
        var storedPresentation = await PresentationAsync(catalog.Id, scope, ct);
        if (storedPresentation is null) return ManualRead.Failed(0, FormOfferErrors.CatalogUnavailableCode);

        var fields = FormCatalogField.ListFromJson(storedPresentation.FieldsJson);
        if (!TryResolveLayout(ownPresentation, storedPresentation.Presentation, fields, catalog.ValueType, out var layout))
        {
            return ManualRead.Failed(catalog.ActiveItems, FormOfferErrors.PresentationInvalidCode);
        }

        string[] fieldKeys = [.. layout.Fields.Values.Select(field => field.Key).Distinct(StringComparer.Ordinal)];
        var batch = await catalogReader.ListActiveItemBatchAsync(catalog.Id, fieldKeys, afterPosition: null, take: maxOptions + 1, ct);
        return batch.Count > maxOptions
            ? ManualRead.Failed(catalog.ActiveItems, FormOfferErrors.TooManyOptionsCode)
            : new ManualRead(layout, batch, null);
    }

    private static string PresentationKey(StructuredOptionPresentation? presentation) =>
        presentation is null
            ? string.Empty
            : string.Join('\u001f', presentation.Title ?? []) + '\u001e' + string.Join('\u001f', presentation.Description ?? []);

    private async Task BuildFilteredOfferAsync(
        StructuredFormQuestion question,
        FormCatalogStoredRow catalog,
        int maxOptions,
        StructuredRecipient recipient,
        OfferScope scope,
        OfferParts built,
        CancellationToken ct)
    {
        var key = (catalog.Id, maxOptions);
        if (!scope.FilteredReads.TryGetValue(key, out var read))
        {
            read = await ReadFilteredAsync(catalog, maxOptions, recipient, ct);
            scope.FilteredReads[key] = read;
        }

        if (read.ExceedsLimit)
        {
            built.Problem(question, read.Total, FormOfferErrors.TooManyOptionsCode, null);
            return;
        }

        if (CheckCountProblem(question, read.Options.Count) is { } countProblem)
        {
            built.Problem(question, read.Options.Count, countProblem.Code, countProblem.MinSelections);
            return;
        }

        built.Offer(question, read.Options);
    }

    private async Task<FilteredRead> ReadFilteredAsync(FormCatalogStoredRow catalog, int maxOptions, StructuredRecipient recipient,
        CancellationToken ct)
    {
        var filters = catalog.Filters!;
        if (catalog.Source == FormCatalogSource.Members)
        {
            var excludedUser = recipient.Kind == StructuredRecipientKind.Member ? recipient.UserId : null;
            var list = await memberDirectory.ListAsync(
                FormCatalogPreviewBuilder.MembersQueryForRecipient(filters, maxOptions, excludedUser), ct);
            return new FilteredRead(list.Total, list.ExceedsLimit,
                [.. list.Rows.Select(row => ToFilteredOption(catalog.Id, row.MemberId, row.Name, row.Details))]);
        }

        var excludedContact = recipient.Kind == StructuredRecipientKind.Contact ? recipient.ContactId : null;
        var page = await contacts.ListAsync(
            FormCatalogPreviewBuilder.ContactsQuery(filters, maxOptions, excludedContact), ct);
        var withTags = filters.Detail == ContactsCatalogSource.Tags;
        return new FilteredRead(page.Total, page.ExceedsLimit,
            [.. page.Contacts.Select(contact => ToFilteredOption(catalog.Id, contact.Id, contact.Name, withTags ? contact.Tags : []))]);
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

    /// <summary>Las ofertas, las cantidades y los impedimentos de una versión, pregunta por pregunta.</summary>
    private sealed class OfferParts(int capacity)
    {
        public Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>> Offers { get; } = new(capacity);
        public List<StructuredOptionCount> OptionCounts { get; } = new(capacity);
        public List<StructuredOfferProblem> Problems { get; } = [];

        public void Offer(StructuredFormQuestion question, IReadOnlyList<StructuredOfferedOption> options)
        {
            OptionCounts.Add(new StructuredOptionCount(question.FieldId, question.Label, options.Count));
            Offers[question.FieldId] = options;
        }

        /// <summary>Un impedimento de la pregunta; con <c>TooManyOptions</c> lleva el tope que pasó (200 o 20), que la pantalla muestra.</summary>
        public void Problem(StructuredFormQuestion question, int count, string code, int? minSelections)
        {
            var maxOptions = code == FormOfferErrors.TooManyOptionsCode ? MaxOptionsFor(question.Type) : (int?)null;
            OptionCounts.Add(new StructuredOptionCount(question.FieldId, question.Label, count));
            Problems.Add(new StructuredOfferProblem(question.FieldId, question.Label, code, minSelections, maxOptions));
            Offers[question.FieldId] = [];
        }
    }

    /// <summary>Lo leído y armado una sola vez por llamada: presentaciones, cultura y listas por catálogo, tope y presentación.</summary>
    private sealed class OfferScope(string? cultureName)
    {
        public string? CultureName => cultureName;
        public DisplayFormatContext? Culture { get; set; }
        public Dictionary<Guid, FormCatalogPresentationRow?> Presentations { get; } = [];
        public Dictionary<(Guid CatalogId, int MaxOptions, string Presentation), ManualRead> ManualReads { get; } = [];
        public Dictionary<(Guid CatalogId, int MaxOptions), FilteredRead> FilteredReads { get; } = [];
    }

    /// <summary>Las filas activas de un catálogo manual hasta el tope, o el impedimento que no depende de la pregunta.</summary>
    private sealed class ManualRead(FormCatalogPresentationLayout? layout, IReadOnlyList<FormCatalogStoredItemRow> rows,
        (int Count, string Code)? problem)
    {
        public FormCatalogPresentationLayout? Layout => layout;
        public IReadOnlyList<FormCatalogStoredItemRow> Rows => rows;
        public (int Count, string Code)? Problem => problem;
        public bool IsFormatted { get; set; }
        public IReadOnlyList<StructuredOfferedOption>? Options { get; set; }

        public static ManualRead Failed(int count, string code) => new(null, [], (count, code));
    }

    /// <summary>Las personas o los clientes que deja pasar el filtro de un catálogo, hasta el tope.</summary>
    private sealed record FilteredRead(int Total, bool ExceedsLimit, IReadOnlyList<StructuredOfferedOption> Options);
}
