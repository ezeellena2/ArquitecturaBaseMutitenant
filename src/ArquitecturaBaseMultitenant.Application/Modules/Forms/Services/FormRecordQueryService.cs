using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lee las respuestas de un formulario (E15, B4, B6 y B7): el esquema de columnas se arma una vez por pedido con las versiones fijas
/// (<see cref="FormRecordQueryResolver"/>, que comparte con el Excel), la política decide los filtros, el orden y las dimensiones de
/// «Filtros» contra él y el lector aplica <c>FormRecordQueryFilters</c>, la
/// única función de filtros y orden, también para ubicar una respuesta en la planilla. Solo lee: no abre UoW. El permiso lo comprueba
/// la ruta antes que el recurso; un formulario ajeno o inexistente da el mismo <see cref="FormDefinitionErrors.NotFound"/>, y una
/// respuesta ausente, ajena, de otro formulario o que los filtros dejan afuera, el mismo <see cref="FormRecordErrors.NotFound"/>. Los
/// logs no llevan filtros, textos buscados ni personas.
/// </summary>
internal sealed class FormRecordQueryService(
    IFormRecordReader reader,
    FormRecordQueryResolver resolver,
    FormRecordFiltersPolicy filtersPolicy,
    FormRecordRowBuilder rowBuilder,
    FormRecordFacetsBuilder facets,
    FormRecordDetailBuilder details,
    IRequestValidator validator,
    TimeProvider clock,
    ILogger<FormRecordQueryService> logger) : IFormRecordQueryService
{
    public Task<Result<FormRecordColumnsResponse>> GetColumnsAsync(Guid formId, CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization) =>
        OperationLog.RunAsync<FormRecordColumnsResponse>(logger, clock, "GetFormRecordColumns", async () =>
        {
            var schema = await resolver.ResolveSchemaAsync(formId, scope, cancellationToken);
            if (schema.IsFailure) return schema.Error;
            var response = schema.Value.Response;
            return await resolver.CanResolveRulesAsync(schema.Value, cancellationToken)
                ? response with { UnresolvedActionCount = await reader.CountUnresolvedAsync(formId, cancellationToken) }
                : response;
        });

    public Task<Result<PagedResult<FormRecordRowResponse>>> SearchAsync(Guid formId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormRecordRowResponse>>(logger, clock, "SearchFormRecords", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var loaded = await resolver.ResolveSchemaAsync(formId, scope, cancellationToken);
            if (loaded.IsFailure) return loaded.Error;
            var schema = loaded.Value;
            var decided = await resolver.DecideAsync(schema, request.Filters, request, zoneWanted: false, cancellationToken);
            if (decided.IsFailure) return decided.Error;

            var page = await reader.SearchAsync(decided.Value.Query, request, cancellationToken);
            return await rowBuilder.BuildAsync(schema, page, cancellationToken);
        });
    }

    public Task<Result<FormRecordFacetsResponse>> GetFacetsAsync(Guid formId, FormRecordFacetsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormRecordFacetsResponse>(logger, clock, "GetFormRecordFacets", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var facetScope = await FacetScopeAsync(formId, request.Filters, request.Dimensions, "dimensions", scope, cancellationToken);
            return facetScope.IsFailure ? facetScope.Error : await facets.BuildAsync(facetScope.Value, cancellationToken);
        });
    }

    public Task<Result<PagedResult<FormRecordFacetOptionResponse>>> ListFacetOptionsAsync(Guid formId,
        FormRecordFacetOptionsRequest request, CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormRecordFacetOptionResponse>>(logger, clock, "ListFormRecordFacetOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var facetScope = await FacetScopeAsync(formId, request.Filters, [request.Dimension], "dimension", scope, cancellationToken);
            return facetScope.IsFailure
                ? facetScope.Error
                : await facets.ListOptionsAsync(facetScope.Value, facetScope.Value.Dimensions[0], request.Search, request, cancellationToken);
        });
    }

    public Task<Result<FormRecordDetailResponse>> GetRecordAsync(Guid formId, Guid recordId, CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization) =>
        OperationLog.RunAsync<FormRecordDetailResponse>(logger, clock, "GetFormRecord", async () =>
        {
            var loaded = await resolver.ResolveSchemaAsync(formId, scope, cancellationToken);
            if (loaded.IsFailure) return loaded.Error;
            var schema = loaded.Value;
            // Sin filtros: la respuesta sale de las mismas versiones fijas del pedido que la planilla.
            var decided = await resolver.DecideAsync(schema, filters: null, sort: null, zoneWanted: false, cancellationToken);
            if (decided.IsFailure) return decided.Error;
            if (await reader.FindAsync(decided.Value.Query, recordId, cancellationToken) is not { } record)
                return FormRecordErrors.NotFound;
            return await details.BuildAsync(schema, record, cancellationToken);
        });

    public Task<Result<FormRecordNavigationResponse>> GetNavigationAsync(Guid formId, Guid recordId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormRecordNavigationResponse>(logger, clock, "GetFormRecordNavigation", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var loaded = await resolver.ResolveSchemaAsync(formId, scope, cancellationToken);
            if (loaded.IsFailure) return loaded.Error;
            var schema = loaded.Value;
            var decided = await resolver.DecideAsync(schema, request.Filters, request, zoneWanted: false, cancellationToken);
            if (decided.IsFailure) return decided.Error;
            if (await reader.FindNavigationAsync(decided.Value.Query, recordId, cancellationToken) is not { } navigation)
                return FormRecordErrors.NotFound;
            return navigation;
        });
    }

    // El esquema, las dimensiones pedidas (que se cuentan sin su propio filtro) y los filtros decididos; los rangos de «Recibida» en la
    // zona de quien mira, solo si se pide esa dimensión.
    private async Task<Result<FormRecordFacetScope>> FacetScopeAsync(Guid formId, FormRecordFiltersInput? filters,
        IReadOnlyList<string?>? keys, string field, FormRecordReadScope scope, CancellationToken ct)
    {
        var loaded = await resolver.ResolveSchemaAsync(formId, scope, ct);
        if (loaded.IsFailure) return loaded.Error;
        var schema = loaded.Value;
        var dimensions = FormRecordFiltersPolicy.DecideDimensions(schema, keys, field);
        if (dimensions.IsFailure) return dimensions.Error;

        var rangesWanted = dimensions.Value.Any(dimension => dimension.Kind == FormRecordFacetKind.Received);
        var decided = await resolver.DecideAsync(schema, filters, sort: null, zoneWanted: rangesWanted, ct);
        if (decided.IsFailure) return decided.Error;
        return new FormRecordFacetScope(schema, decided.Value.Query, dimensions.Value,
            decided.Value.TimeZoneId is { } zone && rangesWanted ? filtersPolicy.ReceivedRanges(zone) : null);
    }
}
