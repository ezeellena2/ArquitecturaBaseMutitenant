using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lee lo que necesita cada lectura de respuestas para decidir (E15, B4 a B8): el esquema de columnas, armado una vez por pedido con
/// las versiones fijas, y los filtros y el orden decididos contra él por <see cref="FormRecordFiltersPolicy"/>, con la zona de quien
/// mira cuando hace falta. Lo comparten la planilla, los conteos, el detalle, la navegación y el Excel. No escribe.
/// </summary>
internal sealed class FormRecordQueryResolver(IFormRecordReader reader, FormRecordFiltersPolicy filtersPolicy, IProfileService profiles)
{
    /// <summary>El esquema del formulario, o <c>null</c> si no existe en la organización activa.</summary>
    public async Task<FormRecordSchema?> LoadSchemaAsync(Guid formId, CancellationToken ct) =>
        await reader.FindSchemaSourceAsync(formId, ct) is { } source ? FormRecordColumnsBuilder.Build(source) : null;

    /// <summary>
    /// Los filtros y el orden decididos contra el esquema, con la zona de quien mira: se lee solo para <c>received.preset</c> o si
    /// <paramref name="zoneWanted"/> (la dimensión «Recibida» y el Excel; precisión 8).
    /// </summary>
    public async Task<Result<FormRecordDecidedQuery>> DecideAsync(FormRecordSchema schema, FormRecordFiltersInput? filters,
        SearchFormRecordsRequest? sort, bool zoneWanted, CancellationToken ct)
    {
        var timeZone = await ViewerTimeZoneAsync(filters?.Received?.Preset is not null || zoneWanted, ct);
        if (timeZone.IsFailure) return timeZone.Error;
        var query = filtersPolicy.Decide(schema, filters, sort?.Sort, sort?.SortFieldId, sort?.SortCatalogFieldId, timeZone.Value);
        return query.IsFailure ? query.Error : new FormRecordDecidedQuery(query.Value, timeZone.Value);
    }

    private async Task<Result<string?>> ViewerTimeZoneAsync(bool wanted, CancellationToken ct)
    {
        if (!wanted) return Result.Success<string?>(null);
        var profile = await profiles.GetAsync(ct);
        return profile.IsFailure ? profile.Error : profile.Value.TimeZoneId;
    }
}

/// <summary>Los filtros y el orden decididos, y la zona de quien mira si se leyó.</summary>
internal sealed record FormRecordDecidedQuery(FormRecordQuery Query, string? TimeZoneId)
{
    public override string ToString() => nameof(FormRecordDecidedQuery);
}
