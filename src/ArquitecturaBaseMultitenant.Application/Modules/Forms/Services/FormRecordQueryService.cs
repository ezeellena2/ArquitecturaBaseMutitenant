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
/// Lee las respuestas de un formulario (E15, B4): el esquema de columnas se arma una vez por pedido con las versiones fijas, la
/// política decide los filtros y el orden contra él y el lector aplica <c>FormRecordQueryFilters</c>, la única función de filtros y
/// orden. Solo lee: no abre UoW. El permiso lo comprueba la ruta antes que el recurso, y un formulario ajeno o inexistente da el mismo
/// <see cref="FormDefinitionErrors.NotFound"/>. Los logs no llevan filtros, textos buscados ni personas.
/// </summary>
internal sealed class FormRecordQueryService(
    IFormRecordReader reader,
    FormRecordFiltersPolicy filtersPolicy,
    FormRecordRowBuilder rowBuilder,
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
            var timeZone = await ViewerTimeZoneAsync(request.Filters, cancellationToken);
            if (timeZone.IsFailure) return timeZone.Error;

            var query = filtersPolicy.Decide(schema, request.Filters, request.Sort, request.SortFieldId, request.SortCatalogFieldId,
                timeZone.Value);
            if (query.IsFailure) return query.Error;

            var page = await reader.SearchAsync(query.Value, request, cancellationToken);
            return await rowBuilder.BuildAsync(schema, page, cancellationToken);
        });
    }

    private async Task<FormRecordSchema?> LoadSchemaAsync(Guid formId, CancellationToken ct) =>
        await reader.FindSchemaSourceAsync(formId, ct) is { } source ? FormRecordColumnsBuilder.Build(source) : null;

    /// <summary>La zona de quien mira, que hace falta solo para resolver <c>received.preset</c> (precisión 8).</summary>
    private async Task<Result<string?>> ViewerTimeZoneAsync(FormRecordFiltersInput? filters, CancellationToken ct)
    {
        if (filters?.Received?.Preset is null) return Result.Success<string?>(null);
        var profile = await profiles.GetAsync(ct);
        return profile.IsFailure ? profile.Error : profile.Value.TimeZoneId;
    }
}
