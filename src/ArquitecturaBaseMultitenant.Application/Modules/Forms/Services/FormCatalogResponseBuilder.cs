using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using CatalogFilters = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogFilters;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma las respuestas de lectura de los catálogos de la organización (E12 y E13): las filas del listado con su estado
/// «No se puede usar» (<see cref="FormCatalogFiltersPolicy"/>), el detalle completo con filtros, muestra, autor de la última
/// edición, permiso de administración, campos con el nombre de su fuente y conteo de valores, presentación en WhatsApp y avisos de
/// lo que no entra (<see cref="FormCatalogPresentationBuilder"/>), y los avisos de presentación por página de opciones.
/// </summary>
internal sealed class FormCatalogResponseBuilder(IFormCatalogReader reader, IFormReader formReader,
    IFormFolderReader folderReader, FormCatalogPresentationBuilder presentations, FormCatalogFiltersPolicy filters,
    IUserDisplayNameReader names, FormReaderAccessResolver access)
{
    public async Task<Result<PagedResult<FormCatalogUsedByRow>>> ListUsedByAsync(Guid catalogId, CatalogUsedByRequest request,
        CancellationToken ct)
    {
        if (await reader.FindAsync(catalogId, ct) is null) return FormCatalogErrors.NotFound;
        return await formReader.ListUsingCatalogAsync(catalogId, request, ct);
    }

    public Task<bool> CanReadFormsAsync(CancellationToken ct) =>
        access.HasAsync(Permissions.Forms.Read, ct);

    /// <summary>Las filas del listado con su estado «No se puede usar» y «Lo usan» calculados en bloque para toda la página.</summary>
    public async Task<IReadOnlyList<FormCatalogRow>> RowsAsync(IReadOnlyList<FormCatalogStoredRow> catalogs,
        bool? contactsChannelAvailable, bool canReadForms, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        var states = await filters.DecideStatesAsync(catalogs, contactsChannelAvailable, ct);
        var usedByCounts = canReadForms && catalogs.Count > 0
            ? await formReader.ListCatalogUsageCountsAsync([.. catalogs.Select(catalog => catalog.Id)], ct)
            : null;
        var badges = catalogs.Count > 0
            ? await folderReader.ListCatalogBadgesAsync([.. catalogs.Select(catalog => catalog.Id)], FormFolderLimits.MaxRowFolderBadges, ct)
            : null;
        var canEditIcons = catalogs.Count > 0 && access.OffersIconEditing(await access.HasAsync(Permissions.Forms.CatalogsManage, ct));
        return [.. catalogs.Select(catalog => ToRow(
            catalog,
            states[catalog.Id].Reason,
            usedByCounts is null ? null : usedByCounts.GetValueOrDefault(catalog.Id, 0),
            badges?.GetValueOrDefault(catalog.Id), canEditIcons))];
    }

    /// <summary>El detalle completo de un catálogo leído, con filtros, muestra, permisos, campos, presentación, avisos y «Lo usan».</summary>
    public async Task<FormCatalogResponse> DetailAsync(FormCatalogStoredRow catalog, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var state = (await filters.DecideStatesAsync([catalog], ct))[catalog.Id];
        var reason = state.Reason;
        // La muestra con las reglas de las listas de ejemplos (KAN-158 y KAN-159): el detalle no muestra más que ellas.
        var sample = catalog.Filters?.SampleId is { } sampleId ? await filters.FindVisibleSampleAsync(catalog.Source, sampleId, ct) : null;
        var authors = new[] { catalog.ModifiedBy, catalog.Proposal?.RequestedByUserId }.OfType<Guid>().Distinct().ToArray();
        var labels = authors.Length == 0 ? null : await names.FindAsync(authors, ct);
        var modifiedBy = catalog.ModifiedBy is { } modifierId ? labels?.GetValueOrDefault(modifierId) : null;
        var proposal = catalog.Proposal is { } origin
            ? new FormCatalogProposalResponse(origin.RequestedByUserId is { } id ? labels?.GetValueOrDefault(id) : null,
                origin.Channel, origin.RequestedAtUtc)
            : null;
        var granted = await access.GrantedAsync(ct);
        var canManage = granted.Contains(Permissions.Forms.CatalogsManage, StringComparer.Ordinal);
        var canReadForms = granted.Contains(Permissions.Forms.Read, StringComparer.Ordinal);
        var (fields, presentation, issues) = await FieldsOfAsync(catalog, canReadForms, ct);
        int? usedByCount = canReadForms
            ? (await formReader.ListCatalogUsageCountsAsync([catalog.Id], ct)).GetValueOrDefault(catalog.Id, 0)
            : null;
        return new FormCatalogResponse(catalog.Id, catalog.Name, catalog.Description, catalog.Source, catalog.ValueType,
            ToResponse(catalog.Filters), state.Roles, state.Companies, sample, catalog.IsActive, catalog.IsActive && reason is null,
            reason, canManage, new FormCatalogItemCounts(catalog.TotalItems, catalog.ActiveItems), catalog.ModifiedAtUtc, modifiedBy,
            catalog.Version, fields, presentation, issues, usedByCount)
        {
            IsProposal = catalog.IsPendingProposal,
            Icon = catalog.Icon,
            IconEditingEnabled = access.OffersIconEditing(canManage) && catalog.IsActive && !catalog.IsPendingProposal,
            Proposal = proposal,
        };
    }

    /// <summary>La página de opciones con el aviso de lo que no entra en WhatsApp en cada una (<c>presentationIssue</c>).</summary>
    public Task<PagedResult<FormCatalogItemRow>> ItemsWithIssuesAsync(FormCatalogStoredRow catalog, PagedResult<FormCatalogItemRow> page,
        CancellationToken ct) =>
        presentations.WithIssuesAsync(catalog, page, ct);

    private static FormCatalogRow ToRow(FormCatalogStoredRow catalog, FormCatalogUnusableReason? reason, int? usedByCount,
        FormFolderBadgesRow? badges, bool canEditIcons) =>
        new(catalog.Id, catalog.Name, catalog.Description, catalog.Source, catalog.ValueType,
            catalog.Source == FormCatalogSource.Manual ? catalog.TotalItems : null, catalog.IsActive, catalog.IsActive && reason is null,
            reason, usedByCount)
        {
            IsProposal = catalog.IsPendingProposal,
            Icon = catalog.Icon,
            IconEditingEnabled = canEditIcons && catalog.IsActive && !catalog.IsPendingProposal,
            Folders = badges?.Badges ?? [],
            FolderCount = badges?.TotalCount ?? 0,
        };

    /// <summary>
    /// Los campos del detalle en su orden, primero los activos y después los quitados, con el nombre de su fuente, cuántas opciones
    /// tienen un valor y si algún formulario los usa (<c>inUse</c> siempre, y <c>usedIn</c> con hasta 3 preguntas si tiene <c>forms.read</c>).
    /// </summary>
    private async Task<(IReadOnlyList<FormCatalogFieldDetail> Fields, FormCatalogPresentationDetail Presentation,
        FormCatalogPresentationIssues Issues)> FieldsOfAsync(FormCatalogStoredRow catalog, bool canReadForms, CancellationToken ct)
    {
        var stored = await reader.FindFieldsAsync(catalog.Id, ct);
        if (stored is null) return ([], FormCatalogPresentationDetail.Default, FormCatalogPresentationIssues.None);
        var fields = FormCatalogField.ListFromJson(stored.FieldsJson).OrderBy(field => field.Position).ToList();
        var presentation = FormCatalogPresentation.FromJson(stored.Presentation);
        Guid[] sourceIds = [.. fields.Select(field => field.SourceCatalogId).OfType<Guid>().Distinct()];
        var sources = (await reader.ListFieldSourcesAsync(sourceIds, ct)).ToDictionary(source => source.Id, source => source.Name);
        var fieldIds = fields.Select(field => field.Id).ToArray();
        var usagesByField = fieldIds.Length == 0
            ? []
            : (await formReader.ListCatalogFieldUsagesAsync(catalog.Id, fieldIds, FormCatalogLimits.MaxFieldUsages, ct))
                .GroupBy(row => row.CatalogFieldId)
                .ToDictionary(group => group.Key, group => group.Select(row => row.Usage).Distinct().ToArray());

        return ([.. fields.Select(field =>
            {
                var used = usagesByField.GetValueOrDefault(field.Id);
                var inUse = used is { Length: > 0 };
                IReadOnlyList<FormCatalogFieldUsage>? usedIn = canReadForms
                    ? [.. (used ?? []).Take(FormCatalogLimits.MaxFieldUsages)]
                    : null;
                return new FormCatalogFieldDetail(field.Id, field.Key, field.Name, field.Type, field.SourceCatalogId,
                    field.SourceCatalogId is { } sourceId ? sources.GetValueOrDefault(sourceId) : null, field.Required, field.Unique,
                    field.MaxLength, field.Min, field.Max, field.IsActive, stored.ValuesCount.GetValueOrDefault(field.Key),
                    inUse, usedIn, field.Role);
            })],
            new FormCatalogPresentationDetail(presentation.Title, presentation.Description),
            await presentations.IssuesAsync(catalog, presentation, fields, ct));
    }

    private static Models.FormCatalogFilters? ToResponse(CatalogFilters? saved) => saved is null ? null : new(saved.SourceVersion,
        [.. saved.Conditions.Select(condition => new Models.FormCatalogCondition(condition.Column, condition.Operator, condition.Values))],
        saved.ExcludeRecipient, saved.Detail,
        saved.Sort is null ? null : new Models.FormCatalogFilterSort(saved.Sort.Column, saved.Sort.Descending));
}
