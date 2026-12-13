using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lee lo que necesita cada lectura de respuestas para decidir (E15, B4 a B8): el esquema de columnas, armado una vez por pedido con
/// las versiones fijas, y los filtros y el orden decididos contra él por <see cref="FormRecordFiltersPolicy"/>, con la zona de quien
/// mira cuando hace falta. Lo comparten la planilla, los conteos, el detalle, la navegación y el Excel. No escribe.
/// </summary>
internal sealed class FormRecordQueryResolver(IFormRecordReader reader, FormRecordFiltersPolicy filtersPolicy, IProfileService profiles,
    IPermissionService permissions, ICurrentUser user, ITenantSettingsReader tenantSettings, FormEntryAccessGuard entryAccess)
{
    /// <summary>
    /// El esquema del formulario, o <c>null</c> si no existe en la organización activa. Uno que nunca se publicó solo tiene el
    /// nombre del borrador: para quien ve respuestas sin <c>forms.read</c> tampoco existe, como en la lista de publicados (79).
    /// </summary>
    public async Task<FormRecordSchema?> LoadSchemaAsync(Guid formId, CancellationToken ct, Guid? ownRespondentUserId = null)
    {
        if (await reader.FindSchemaSourceAsync(formId, ct, ownRespondentUserId) is not { } source) return null;
        if (source.ActiveVersionId is null && !await CanReadDesignAsync(ct)) return null;
        return FormRecordColumnsBuilder.Build(source) with { OwnRespondentUserId = ownRespondentUserId };
    }

    public async Task<Result<FormRecordSchema>> ResolveSchemaAsync(Guid formId, FormRecordReadScope scope, CancellationToken ct)
    {
        Guid? ownerId = null;
        if (scope == FormRecordReadScope.Own)
        {
            var member = await entryAccess.CheckMemberAsync(ct);
            if (member.IsFailure) return member.Error;
            ownerId = member.Value;
        }

        var schema = await LoadSchemaAsync(formId, ct, ownerId);
        return schema is null ? FormDefinitionErrors.NotFound : schema;
    }

    /// <summary>
    /// Los filtros y el orden decididos contra el esquema, con la zona de quien mira: se lee solo para <c>received.preset</c> o si
    /// <paramref name="zoneWanted"/> (la dimensión «Recibida» y el Excel; precisión 8).
    /// </summary>
    public async Task<Result<FormRecordDecidedQuery>> DecideAsync(FormRecordSchema schema, FormRecordFiltersInput? filters,
        SearchFormRecordsRequest? sort, bool zoneWanted, CancellationToken ct)
    {
        if (filters?.UnresolvedActions is not null && !await CanResolveRulesAsync(schema, ct))
            return Error.Forbidden("Http.Forbidden", "You do not have permission to view the unresolved queue.");
        var timeZone = await ViewerTimeZoneAsync(filters?.Received?.Preset is not null || zoneWanted, ct);
        if (timeZone.IsFailure) return timeZone.Error;
        var query = filtersPolicy.Decide(schema, filters, sort?.Sort, sort?.SortFieldId, sort?.SortCatalogFieldId, timeZone.Value);
        return query.IsFailure ? query.Error : new FormRecordDecidedQuery(
            query.Value with { OwnRespondentUserId = schema.OwnRespondentUserId }, timeZone.Value);
    }

    public Task<bool> CanResolveRulesAsync(FormRecordSchema schema, CancellationToken ct) =>
        schema.OwnRespondentUserId is null && user.UserId is { } me
            ? permissions.HasPermissionAsync(me, Permissions.Forms.RulesManage, ct)
            : Task.FromResult(false);

    private Task<bool> CanReadDesignAsync(CancellationToken ct) => user.UserId is { } me
        ? permissions.HasPermissionAsync(me, Permissions.Forms.Read, ct)
        : Task.FromResult(false);

    internal async Task<Result<string?>> ViewerTimeZoneAsync(bool wanted, CancellationToken ct)
    {
        if (!wanted) return Result.Success<string?>(null);
        if (user.IntegrationCredentialId is not null)
            return (await tenantSettings.FindCurrentAsync(ct))?.DefaultTimeZoneId ?? TimeZoneInfo.Utc.Id;
        var profile = await profiles.GetAsync(ct);
        return profile.IsFailure ? profile.Error : profile.Value.TimeZoneId;
    }
}

/// <summary>Los filtros y el orden decididos, y la zona de quien mira si se leyó.</summary>
internal sealed record FormRecordDecidedQuery(FormRecordQuery Query, string? TimeZoneId)
{
    public override string ToString() => nameof(FormRecordDecidedQuery);
}
