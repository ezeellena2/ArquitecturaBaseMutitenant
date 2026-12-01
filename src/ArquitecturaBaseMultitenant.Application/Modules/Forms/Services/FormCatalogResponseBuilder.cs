using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using CatalogFilters = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogFilters;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las respuestas de lectura de los catálogos de la organización (E12 y E13): las filas del listado con su estado
/// «No se puede usar» (<see cref="FormCatalogFiltersPolicy"/>), el detalle completo con filtros, muestra, autor de la última
/// edición, permiso de administración, campos con el nombre de su fuente y conteo de valores, presentación en WhatsApp y avisos de
/// lo que no entra (<see cref="FormCatalogPresentationBuilder"/>), y los avisos de presentación por página de opciones.
/// </summary>
internal sealed class FormCatalogResponseBuilder(IFormCatalogReader reader, FormCatalogPresentationBuilder presentations,
    FormCatalogFiltersPolicy filters, IUserDisplayNameReader names, IPermissionService permissions, ICurrentUser user)
{
    /// <summary>Las filas del listado con su estado «No se puede usar» calculado en bloque para toda la página.</summary>
    public async Task<IReadOnlyList<FormCatalogRow>> RowsAsync(IReadOnlyList<FormCatalogStoredRow> catalogs,
        bool? contactsChannelAvailable, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        var states = await filters.DecideStatesAsync(catalogs, contactsChannelAvailable, ct);
        return [.. catalogs.Select(catalog => ToRow(catalog, states[catalog.Id].Reason))];
    }

    /// <summary>El detalle completo de un catálogo leído, con filtros, muestra, permisos, campos, presentación y avisos.</summary>
    public async Task<FormCatalogResponse> DetailAsync(FormCatalogStoredRow catalog, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var state = (await filters.DecideStatesAsync([catalog], ct))[catalog.Id];
        var reason = state.Reason;
        var sample = await SampleAsync(catalog, ct);
        string? modifiedBy = null;
        if (catalog.ModifiedBy is { } modifierId) modifiedBy = (await names.FindAsync([modifierId], ct)).GetValueOrDefault(modifierId);
        var canManage = user.UserId is { } me && await permissions.HasPermissionAsync(me, Permissions.Forms.CatalogsManage, ct);
        var (fields, presentation, issues) = await FieldsOfAsync(catalog, ct);
        return new FormCatalogResponse(catalog.Id, catalog.Name, catalog.Description, catalog.Source, catalog.ValueType,
            ToResponse(catalog.Filters), state.Roles, state.Companies, sample, catalog.IsActive, catalog.IsActive && reason is null,
            reason, canManage, new FormCatalogItemCounts(catalog.TotalItems, catalog.ActiveItems), catalog.ModifiedAtUtc, modifiedBy,
            catalog.Version, fields, presentation, issues);
    }

    /// <summary>
    /// La persona o el cliente de ejemplo guardado. Las empresas de la persona (<c>detail</c>) van solo a quien tiene
    /// <c>users.read</c>, como en <c>sample-members</c> (KAN-159): sin él, solo el nombre, también con <c>formcatalogs.manage</c>.
    /// </summary>
    private async Task<FormCatalogSample?> SampleAsync(FormCatalogStoredRow catalog, CancellationToken ct)
    {
        if (catalog.Filters?.SampleId is not { } sampleId) return null;
        var sample = await filters.FindSampleAsync(catalog.Source, sampleId, ct);
        if (catalog.Source != FormCatalogSource.Members || sample?.Detail is null) return sample;
        var canReadUsers = user.UserId is { } me && await permissions.HasPermissionAsync(me, Permissions.Users.Read, ct);
        return canReadUsers ? sample : sample with { Detail = null };
    }

    /// <summary>La página de opciones con el aviso de lo que no entra en WhatsApp en cada una (<c>presentationIssue</c>).</summary>
    public Task<PagedResult<FormCatalogItemRow>> ItemsWithIssuesAsync(FormCatalogStoredRow catalog, PagedResult<FormCatalogItemRow> page,
        CancellationToken ct) =>
        presentations.WithIssuesAsync(catalog, page, ct);

    private static FormCatalogRow ToRow(FormCatalogStoredRow catalog, FormCatalogUnusableReason? reason) =>
        new(catalog.Id, catalog.Name, catalog.Description, catalog.Source, catalog.ValueType,
            catalog.Source == FormCatalogSource.Manual ? catalog.TotalItems : null, catalog.IsActive, catalog.IsActive && reason is null,
            reason);

    /// <summary>
    /// Los campos del detalle en su orden, primero los activos y después los quitados, con el nombre de su fuente y cuántas opciones
    /// tienen un valor; lo que arma el título y la descripción en WhatsApp, y cuántas opciones activas no entran.
    /// </summary>
    private async Task<(IReadOnlyList<FormCatalogFieldDetail> Fields, FormCatalogPresentationDetail Presentation,
        FormCatalogPresentationIssues Issues)> FieldsOfAsync(FormCatalogStoredRow catalog, CancellationToken ct)
    {
        var stored = await reader.FindFieldsAsync(catalog.Id, ct);
        if (stored is null) return ([], FormCatalogPresentationDetail.Default, FormCatalogPresentationIssues.None);
        var fields = FormCatalogField.ListFromJson(stored.FieldsJson).OrderBy(field => field.Position).ToList();
        var presentation = FormCatalogPresentation.FromJson(stored.Presentation);
        Guid[] sourceIds = [.. fields.Select(field => field.SourceCatalogId).OfType<Guid>().Distinct()];
        var sources = (await reader.ListFieldSourcesAsync(sourceIds, ct)).ToDictionary(source => source.Id, source => source.Name);
        return ([.. fields.Select(field => new FormCatalogFieldDetail(field.Id, field.Key, field.Name, field.Type, field.SourceCatalogId,
                field.SourceCatalogId is { } sourceId ? sources.GetValueOrDefault(sourceId) : null, field.Required, field.Unique,
                field.MaxLength, field.Min, field.Max, field.IsActive, stored.ValuesCount.GetValueOrDefault(field.Key)))],
            new FormCatalogPresentationDetail(presentation.Title, presentation.Description),
            await presentations.IssuesAsync(catalog, presentation, fields, ct));
    }

    private static Models.FormCatalogFilters? ToResponse(CatalogFilters? saved) => saved is null ? null : new(saved.SourceVersion,
        [.. saved.Conditions.Select(condition => new Models.FormCatalogCondition(condition.Column, condition.Operator, condition.Values))],
        saved.ExcludeRecipient, saved.Detail,
        saved.Sort is null ? null : new Models.FormCatalogFilterSort(saved.Sort.Column, saved.Sort.Descending));
}
