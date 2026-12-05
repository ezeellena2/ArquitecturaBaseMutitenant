using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lee las respuestas de un formulario (E15, B4, B6 y B7): el esquema de columnas se arma una vez por pedido con las versiones fijas, la
/// política decide los filtros, el orden y las dimensiones de «Filtros» contra él y el lector aplica <c>FormRecordQueryFilters</c>, la
/// única función de filtros y orden, también para ubicar una respuesta en la planilla. Solo lee: no abre UoW. El permiso lo comprueba
/// la ruta antes que el recurso; un formulario ajeno o inexistente da el mismo <see cref="FormDefinitionErrors.NotFound"/>, y una
/// respuesta ausente, ajena, de otro formulario o que los filtros dejan afuera, el mismo <see cref="FormRecordErrors.NotFound"/>. Los
/// logs no llevan filtros, textos buscados ni personas.
/// </summary>
internal sealed class FormRecordQueryService(
    IFormRecordReader reader,
    FormRecordFiltersPolicy filtersPolicy,
    FormRecordRowBuilder rowBuilder,
    FormRecordFacetsBuilder facets,
    FormRecordDetailBuilder details,
    IProfileService profiles,
    IRequestValidator validator,
    TimeProvider clock,
    ILogger<FormRecordQueryService> logger) : IFormRecordQueryService
{
    public Task<Result<FormRecordColumnsResponse>> GetColumnsAsync(Guid formId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormRecordColumnsResponse>(logger, clock, "GetFormRecordColumns", async () =>
            await LoadSchemaAsync(formId, cancellationToken) is { } schema ? schema.Response : FormDefinitionErrors.NotFound);

    public Task<Result<PagedResult<FormRecordRowResponse>>> SearchAsync(Guid formId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormRecordRowResponse>>(logger, clock, "SearchFormRecords", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await LoadSchemaAsync(formId, cancellationToken) is not { } schema) return FormDefinitionErrors.NotFound;
            var decided = await DecideAsync(schema, request.Filters, request, rangesWanted: false, cancellationToken);
            if (decided.IsFailure) return decided.Error;

            var page = await reader.SearchAsync(decided.Value.Query, request, cancellationToken);
            return await rowBuilder.BuildAsync(schema, page, cancellationToken);
        });
    }

    public Task<Result<FormRecordFacetsResponse>> GetFacetsAsync(Guid formId, FormRecordFacetsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormRecordFacetsResponse>(logger, clock, "GetFormRecordFacets", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var scope = await FacetScopeAsync(formId, request.Filters, request.Dimensions, "dimensions", cancellationToken);
            return scope.IsFailure ? scope.Error : await facets.BuildAsync(scope.Value, cancellationToken);
        });
    }

    public Task<Result<PagedResult<FormRecordFacetOptionResponse>>> ListFacetOptionsAsync(Guid formId,
        FormRecordFacetOptionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormRecordFacetOptionResponse>>(logger, clock, "ListFormRecordFacetOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var scope = await FacetScopeAsync(formId, request.Filters, [request.Dimension], "dimension", cancellationToken);
            return scope.IsFailure
                ? scope.Error
                : await facets.ListOptionsAsync(scope.Value, scope.Value.Dimensions[0], request.Search, request, cancellationToken);
        });
    }

    public Task<Result<FormRecordDetailResponse>> GetRecordAsync(Guid formId, Guid recordId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<FormRecordDetailResponse>(logger, clock, "GetFormRecord", async () =>
        {
            if (await LoadSchemaAsync(formId, cancellationToken) is not { } schema) return FormDefinitionErrors.NotFound;
            // Sin filtros: la respuesta sale de las mismas versiones fijas del pedido que la planilla.
            var decided = await DecideAsync(schema, filters: null, sort: null, rangesWanted: false, cancellationToken);
            if (decided.IsFailure) return decided.Error;
            if (await reader.FindAsync(decided.Value.Query, recordId, cancellationToken) is not { } record)
                return FormRecordErrors.NotFound;
            return await details.BuildAsync(schema, record, cancellationToken);
        });

    public Task<Result<FormRecordNavigationResponse>> GetNavigationAsync(Guid formId, Guid recordId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormRecordNavigationResponse>(logger, clock, "GetFormRecordNavigation", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await LoadSchemaAsync(formId, cancellationToken) is not { } schema) return FormDefinitionErrors.NotFound;
            var decided = await DecideAsync(schema, request.Filters, request, rangesWanted: false, cancellationToken);
            if (decided.IsFailure) return decided.Error;
            if (await reader.FindNavigationAsync(decided.Value.Query, recordId, cancellationToken) is not { } navigation)
                return FormRecordErrors.NotFound;
            return navigation;
        });
    }

    private async Task<FormRecordSchema?> LoadSchemaAsync(Guid formId, CancellationToken ct) =>
        await reader.FindSchemaSourceAsync(formId, ct) is { } source ? FormRecordColumnsBuilder.Build(source) : null;

    // El esquema, las dimensiones pedidas (que se cuentan sin su propio filtro) y los filtros decididos; los rangos de «Recibida» en la
    // zona de quien mira, solo si se pide esa dimensión.
    private async Task<Result<FormRecordFacetScope>> FacetScopeAsync(Guid formId, FormRecordFiltersInput? filters,
        IReadOnlyList<string?>? keys, string field, CancellationToken ct)
    {
        if (await LoadSchemaAsync(formId, ct) is not { } schema) return FormDefinitionErrors.NotFound;
        var dimensions = FormRecordFiltersPolicy.DecideDimensions(schema, keys, field);
        if (dimensions.IsFailure) return dimensions.Error;

        var rangesWanted = dimensions.Value.Any(dimension => dimension.Kind == FormRecordFacetKind.Received);
        var decided = await DecideAsync(schema, filters, sort: null, rangesWanted, ct);
        if (decided.IsFailure) return decided.Error;
        return new FormRecordFacetScope(schema, decided.Value.Query, dimensions.Value,
            decided.Value.TimeZoneId is { } zone && rangesWanted ? filtersPolicy.ReceivedRanges(zone) : null);
    }

    // Los filtros y el orden decididos contra el esquema, con la zona de quien mira cuando hace falta para «Recibida».
    private async Task<Result<(FormRecordQuery Query, string? TimeZoneId)>> DecideAsync(FormRecordSchema schema,
        FormRecordFiltersInput? filters, SearchFormRecordsRequest? sort, bool rangesWanted, CancellationToken ct)
    {
        var timeZone = await ViewerTimeZoneAsync(filters?.Received?.Preset is not null || rangesWanted, ct);
        if (timeZone.IsFailure) return timeZone.Error;
        var query = filtersPolicy.Decide(schema, filters, sort?.Sort, sort?.SortFieldId, sort?.SortCatalogFieldId, timeZone.Value);
        return query.IsFailure ? query.Error : (query.Value, timeZone.Value);
    }

    /// <summary>La zona de quien mira, que hace falta solo para <c>received.preset</c> y la dimensión «Recibida» (precisión 8).</summary>
    private async Task<Result<string?>> ViewerTimeZoneAsync(bool wanted, CancellationToken ct)
    {
        if (!wanted) return Result.Success<string?>(null);
        var profile = await profiles.GetAsync(ct);
        return profile.IsFailure ? profile.Error : profile.Value.TimeZoneId;
    }
}
