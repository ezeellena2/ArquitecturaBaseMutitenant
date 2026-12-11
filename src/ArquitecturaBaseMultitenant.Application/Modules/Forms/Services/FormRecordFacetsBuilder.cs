using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las opciones de «Filtros» con sus conteos (E15, B6, precisión 7 y decisión 143): cada dimensión ignora solo su propio filtro y
/// trae hasta 20 opciones con <c>hasMore</c>, y «Mostrar N más» pide las páginas siguientes, con su búsqueda. Una pregunta con opciones
/// propias ofrece las de todas sus versiones (las de la activa primero, en su orden; <c>retired</c>, las que ya no están); una de
/// catálogo, las que eligió alguna respuesta, con la última etiqueta sellada; las empresas y las personas, las que aparecen en alguna
/// respuesta, con sus nombres por lote y buscadas por nombre entre las que aparecen. «Sin empresa» es <c>none</c> y una persona,
/// <c>Member:&lt;id&gt;</c> o <c>Contact:&lt;id&gt;</c>, con la etiqueta vacía si no hay nombre: el front dice cuál es. Sin escribir.
/// </summary>
internal sealed class FormRecordFacetsBuilder(IFormRecordReader reader, FormRecordRespondentResolver respondents,
    IMemberDirectoryReader members)
{
    // Los valores de sí o no, como los toma la condición «in» (FormRecordCondition).
    private const string YesValue = "true";
    private const string NoValue = "false";

    private static readonly FormRecordFacetOptionsRequest Preview = new() { Page = 1, PageSize = FormLimits.MaxFacetPreviewOptions };

    /// <summary>El total con todos los filtros y, por cada dimensión, sus primeras opciones y, si es una pregunta, sus conteos.</summary>
    public async Task<FormRecordFacetsResponse> BuildAsync(FormRecordFacetScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var total = await reader.CountAsync(scope.Query, ct);
        var built = new List<FormRecordFacetDimensionResponse>(scope.Dimensions.Count);
        foreach (var dimension in scope.Dimensions)
        {
            var page = await ListOptionsAsync(scope, dimension, search: null, Preview, ct);
            var counts = dimension.Question is null ? null : await reader.CountFieldAsync(scope.Query, dimension, ct);
            built.Add(new FormRecordFacetDimensionResponse(dimension.Key, page.Items, page.TotalCount > page.Items.Count,
                counts?.Answered, counts?.Unanswered, counts?.NotAsked));
        }

        return new FormRecordFacetsResponse(total, built);
    }

    /// <summary>Una página de las opciones de una dimensión; se busca en la etiqueta o en el nombre de la empresa o la persona.</summary>
    public Task<PagedResult<FormRecordFacetOptionResponse>> ListOptionsAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, string? search, PagedRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(dimension);
        ArgumentNullException.ThrowIfNull(page);
        var text = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        return dimension switch
        {
            { Kind: FormRecordFacetKind.Company } => CompaniesAsync(scope, dimension, text, page, ct),
            { Kind: FormRecordFacetKind.Respondent } => RespondentsAsync(scope, dimension, text, page, ct),
            { Kind: FormRecordFacetKind.Version } => VersionsAsync(scope, dimension, text, page, ct),
            { Kind: FormRecordFacetKind.Received } => ReceivedAsync(scope, text, page, ct),
            { Kind: FormRecordFacetKind.Channel } => ChannelsAsync(scope, dimension, text, page, ct),
            { Question: { Type: FormQuestionType.YesNo } } => YesNoAsync(scope, dimension, text, page, ct),
            { Question: { Type: FormQuestionType.Choice or FormQuestionType.MultiChoice, CatalogId: { } catalogId } } =>
                CatalogOptionsAsync(scope, dimension, catalogId, text, page, ct),
            { Question: { Type: FormQuestionType.Choice or FormQuestionType.MultiChoice } question } =>
                OwnOptionsAsync(scope, dimension, question, text, page, ct),
            // Un texto, un número o una fecha no tiene opciones: solo sus conteos.
            _ => Task.FromResult(PagedResult.Empty<FormRecordFacetOptionResponse>(page)),
        };
    }

    private async Task<PagedResult<FormRecordFacetOptionResponse>> CompaniesAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, string? search, PagedRequest page, CancellationToken ct)
    {
        HashSet<Guid>? found = null;
        if (search is not null)
        {
            // Entre las empresas de las respuestas, no entre las primeras de la organización con ese nombre.
            Guid[] appear = [.. (await reader.ListFacetIdsAsync(scope.Query, dimension, ct)).Select(row => row.Id)];
            var matches = await members.ListCompaniesMatchingAsync(search, appear, ct);
            found = [.. matches.Select(company => company.Id)];
            if (found.Count == 0) return PagedResult.Empty<FormRecordFacetOptionResponse>(page);
        }

        var rows = await reader.ListFacetOptionsAsync(scope.Query, new FormRecordFacetOptionsQuery(dimension, OnlyIds: found), page, ct);
        Guid[] ids = [.. rows.Items.Where(row => row.Id is not null).Select(row => row.Id!.Value)];
        var names = ids.Length == 0
            ? new Dictionary<Guid, string>()
            : (await members.ListCompaniesByIdAsync(ids, ct)).ToDictionary(company => company.Id, company => company.Name);
        return rows.Map(row => row.Id is { } id
            ? new FormRecordFacetOptionResponse(Value(id), names.GetValueOrDefault(id, string.Empty), row.Count, Retired: false)
            : new FormRecordFacetOptionResponse(FormRecordFiltersInput.WithoutCompany, string.Empty, row.Count, Retired: false));
    }

    private async Task<PagedResult<FormRecordFacetOptionResponse>> RespondentsAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, string? search, PagedRequest page, CancellationToken ct)
    {
        var options = new FormRecordFacetOptionsQuery(dimension);
        if (search is not null)
        {
            // Entre quienes cargaron, no entre los primeros de la organización con ese nombre.
            var appear = await reader.ListFacetIdsAsync(scope.Query, dimension, ct);
            var matches = await respondents.SearchAsync(search,
                appear.Select(row => (row.IsContact ? FormRespondentKind.Contact : FormRespondentKind.Member, (Guid?)row.Id)), ct);
            if (matches.Count == 0) return PagedResult.Empty<FormRecordFacetOptionResponse>(page);
            options = options with
            {
                OnlyIds = matches.Where(match => match.Kind == FormRespondentKind.Member).Select(match => match.Id).ToHashSet(),
                OnlyContactIds = matches.Where(match => match.Kind == FormRespondentKind.Contact).Select(match => match.Id).ToHashSet(),
            };
        }

        var rows = await reader.ListFacetOptionsAsync(scope.Query, options, page, ct);
        var people = rows.Items.Select(row => (Kind(row), row.Id)).ToArray();
        var names = await respondents.FindNamesAsync(people, ct);
        return rows.Map(row =>
        {
            var kind = Kind(row);
            return new FormRecordFacetOptionResponse(FormattableString.Invariant($"{kind}:{row.Id:D}"),
                names.Respondent(kind, row.Id).Name ?? string.Empty, row.Count, Retired: false);
        });
    }

    // Las versiones fijas del pedido, de la más nueva a la más vieja, por su número.
    private async Task<PagedResult<FormRecordFacetOptionResponse>> VersionsAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, string? search, PagedRequest page, CancellationToken ct)
    {
        var counts = await CountsAsync(scope, dimension, ct);
        return Slice(scope.Schema.Versions.OrderByDescending(version => version.Number).Select(version =>
        {
            var number = VersionWireFormatter.Format(version.Number);
            return new FormRecordFacetOptionResponse(number, number, counts.GetValueOrDefault(version.Id), Retired: false);
        }), search, page);
    }

    // Hoy, los últimos siete días y este mes, en la zona de quien mira; la etiqueta es el preset, que el front nombra.
    private async Task<PagedResult<FormRecordFacetOptionResponse>> ReceivedAsync(FormRecordFacetScope scope, string? search,
        PagedRequest page, CancellationToken ct)
    {
        var ranges = scope.Received ?? throw new InvalidOperationException("The received facet needs the viewer's ranges.");
        var counts = await reader.CountReceivedAsync(scope.Query, ranges, ct);
        return Slice(
        [
            Constant(nameof(FormRecordReceivedPreset.Today), counts.Today),
            Constant(nameof(FormRecordReceivedPreset.Last7Days), counts.Last7Days),
            Constant(nameof(FormRecordReceivedPreset.ThisMonth), counts.ThisMonth),
        ], search, page);
    }

    private async Task<PagedResult<FormRecordFacetOptionResponse>> YesNoAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, string? search, PagedRequest page, CancellationToken ct)
    {
        var rows = await reader.ListValueCountsAsync(scope.Query, dimension, ct);
        int Count(bool value) => rows.Where(row => row.Bool == value).Sum(row => row.Count);
        return Slice([Constant(YesValue, Count(true)), Constant(NoValue, Count(false))], search, page);
    }

    private async Task<PagedResult<FormRecordFacetOptionResponse>> ChannelsAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, string? search, PagedRequest page, CancellationToken ct)
    {
        var rows = await reader.ListValueCountsAsync(scope.Query, dimension, ct);
        return Slice(FormRecord.Channels.Select(channel => new FormRecordFacetOptionResponse(channel,
            FormsTexts.Get("RecordExport.Channel." + channel), rows.SingleOrDefault(row => row.Channel == channel)?.Count ?? 0, Retired: false)),
            search, page);
    }

    // Las opciones propias de todas las versiones: las de la activa en su orden y después las retiradas, cada una con la etiqueta de
    // la versión más nueva que la tenía.
    private async Task<PagedResult<FormRecordFacetOptionResponse>> OwnOptionsAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, FormRecordSchemaQuestion question, string? search, PagedRequest page, CancellationToken ct)
    {
        var counts = await CountsAsync(scope, dimension, ct);
        var asked = scope.Schema.Versions.OrderByDescending(version => version.Number)
            .Select(version => (version.Number,
                Question: version.Questions.FirstOrDefault(candidate => candidate.FieldId == question.FieldId)))
            .Where(entry => entry.Question is not null)
            .ToArray();
        var active = asked.FirstOrDefault(entry => entry.Number == scope.Schema.Response.ActiveVersionNumber).Question?.Options ?? [];
        var activeIds = active.Select(option => option.ChoiceId).ToHashSet();
        var retired = asked.SelectMany(entry => entry.Question!.Options)
            .Where(option => !activeIds.Contains(option.ChoiceId))
            .DistinctBy(option => option.ChoiceId);
        FormRecordFacetOptionResponse Option(FormDraftChoice option, bool isRetired) =>
            new(Value(option.ChoiceId), option.Label, counts.GetValueOrDefault(option.ChoiceId), isRetired);
        return Slice(
            [.. active.Select(option => Option(option, isRetired: false)), .. retired.Select(option => Option(option, isRetired: true))],
            search, page);
    }

    private async Task<PagedResult<FormRecordFacetOptionResponse>> CatalogOptionsAsync(FormRecordFacetScope scope,
        FormRecordFacetDimension dimension, Guid catalogId, string? search, PagedRequest page, CancellationToken ct)
    {
        var catalog = scope.Schema.CatalogsById.GetValueOrDefault(catalogId);
        var options = new FormRecordFacetOptionsQuery(dimension, LabelSearch: search,
            ManualCatalogId: catalog?.Source == FormCatalogSource.Manual ? catalogId : null, CatalogMissing: catalog is null);
        var rows = await reader.ListFacetOptionsAsync(scope.Query, options, page, ct);
        return rows.Map(row => new FormRecordFacetOptionResponse(Value(row.Id!.Value), row.Label ?? string.Empty, row.Count, row.Retired));
    }

    private async Task<Dictionary<Guid, int>> CountsAsync(FormRecordFacetScope scope, FormRecordFacetDimension dimension,
        CancellationToken ct) =>
        (await reader.ListValueCountsAsync(scope.Query, dimension, ct))
            .Where(row => row.Id is not null)
            .GroupBy(row => row.Id!.Value)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Count));

    // Una lista que se arma en memoria: se busca sin acentos ni mayúsculas en la etiqueta y se pagina con las guardas de siempre.
    private static PagedResult<FormRecordFacetOptionResponse> Slice(IEnumerable<FormRecordFacetOptionResponse> options, string? search,
        PagedRequest page)
    {
        var wanted = IdentifierNormalizer.FoldDiacritics(search);
        return PagedResult.Slice([.. options.Where(option => wanted.Length == 0
            || IdentifierNormalizer.FoldDiacritics(option.Label).Contains(wanted, StringComparison.Ordinal))], page);
    }

    private static FormRecordFacetOptionResponse Constant(string value, int count) => new(value, value, count, Retired: false);

    private static FormRespondentKind Kind(FormRecordFacetOptionRow row) =>
        row.IsContact ? FormRespondentKind.Contact : FormRespondentKind.Member;

    private static string Value(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);
}
