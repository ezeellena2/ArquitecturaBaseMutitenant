using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Proyecta formularios de la organización activa con orden estable y búsqueda sin acentos (E14, B3).</summary>
internal sealed class FormReader(ApplicationDbContext context, ITenantContext tenantContext,
    IPlatformTenantFeatureAvailability? moduleAvailability = null) : IFormReader, IConversationAgentFormReader
{
    // Los órdenes por las respuestas cuentan las vigentes: sin respuestas, la clave queda al final en los dos sentidos.
    // El estado ordena por su lugar en el circuito, con los dados de baja después de los activos (E17, 264).
    private static readonly SortMap<FormSortRow> Sort = new()
    {
        ["name"] = form => form.Name,
        ["questionCount"] = form => form.QuestionCount,
        ["status"] = form => form.StatusRank,
        ["updatedAtUtc"] = form => form.UpdatedAtUtc,
        [FormListSortFields.AppOnly] = form => form.AppOnly,
        [FormListSortFields.Pending] = form => form.Pending,
        [FormListSortFields.RecordCount] = form => form.RecordCount,
        [FormListSortFields.LastRecordNumber] = form => form.LastRecordNumber,
        [FormListSortFields.LastRecordAtUtc] = form => form.LastRecordAtUtc,
    };

    // overview ordena por el nombre que muestra, el de la versión activa, nunca el del borrador (E15, 79).
    private static readonly SortMap<FormSortRow> OverviewSort = new()
    {
        ["name"] = form => form.ActiveName,
        [FormListSortFields.AppOnly] = form => form.AppOnly,
        [FormListSortFields.Pending] = form => form.Pending,
        [FormListSortFields.RecordCount] = form => form.RecordCount,
        [FormListSortFields.LastRecordNumber] = form => form.LastRecordNumber,
        [FormListSortFields.LastRecordAtUtc] = form => form.LastRecordAtUtc,
    };

    private static readonly SortMap<FormDefinition> UsedBySort = new()
    {
        ["name"] = form => form.Name,
    };

    // Lo que el envío desde el chat lee de un formulario disponible (E17, B2): el de la lista y el de la búsqueda por id.
    private static readonly Expression<Func<FormAvailabilityQueryFilters.FormAvailableRow, FormStoredPublishedVersionRow>>
        AvailableVersionRow = row => new FormStoredPublishedVersionRow(
            row.Form.Id,
            row.Version.Id,
            row.Version.Number,
            row.Form.Prefix,
            row.Version.Name,
            row.Version.Audience,
            row.Version.SubmitLabel,
            row.Version.QuestionsJson,
            row.Version.TitlesJson,
            row.Version.ContentHash,
            row.Version.MaxFileBytes,
            row.Version.AppOnly,
            row.Version.PublishedWithoutNumber)
        {
            OfferWhen = row.Form.OfferWhen,
            DeactivatedAtUtc = row.DeactivatedAtUtc,
            ReadingJson = row.Version.ReadingJson,
            Icon = row.Form.Icon,
        };

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;

        var page = await ListRows(tenantId, request.Search, request.Status, request.ApprovalViewer, overview: false,
                request.FolderId, request.WithoutFolder)
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, row => row.Id)
            .ToPagedResultAsync(request, ct);
        if (page.Items.Count == 0)
        {
            return page.WithItems<FormSummaryResponse>([]);
        }

        var formIds = page.Items.Select(row => row.Id).ToArray();
        var activeVersionIds = page.Items.Select(row => row.ActiveVersionId).OfType<Guid>().Distinct().ToArray();
        var activeVersions = await LoadActiveVersionsAsync(tenantId, activeVersionIds, ct);
        var latestPublications = await LoadLatestSummaryPublicationsAsync(tenantId, formIds, ct);

        return page.Map(row =>
        {
            var active = row.ActiveVersionId is { } activeId ? activeVersions.GetValueOrDefault(activeId) : null;
            return new FormSummaryResponse(
                row.Id,
                row.Name,
                row.Prefix,
                row.Audience,
                row.Status,
                row.QuestionCount,
                AsUtc(row.UpdatedAtUtc),
                active?.Number,
                active?.PublishedAtUtc,
                latestPublications.GetValueOrDefault(row.Id),
                row.RecordCount ?? 0,
                LastRecordOf(row),
                // El ciclo de vida (E17): la baja y si tiene respuestas salen de la fila de estado; los envíos abiertos y el retiro los
                // suma FormListBuilder con lo que dice el canal, fuera de toda transacción.
                AsUtc(row.DeactivatedAtUtc),
                HasRecords: row.HasRecords,
                OpenSends: null,
                Retirement: null)
            {
                Icon = row.Icon,
                AppOnly = row.AppOnly,
                CanLoad = row.CanLoad,
                Pending = row.Pending,
            };
        });
    }

    public async Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        // overview solo ve lo publicado: Active son los publicados que siguen activos, y Deactivated, los dados de baja (E17).
        var status = request.Status switch
        {
            FormOverviewStatusFilter.Deactivated => FormStatusFilter.Deactivated,
            FormOverviewStatusFilter.PendingApproval => FormStatusFilter.PendingApproval,
            _ => FormStatusFilter.Published,
        };
        var page = await ListRows(tenantContext.RequiredTenantId, request.Search, status, request.ApprovalViewer, overview: true,
                request.FolderId, request.WithoutFolder)
            .ApplySort(SortDescriptor.Parse(request.Sort), OverviewSort, DefaultSort, row => row.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(row => new FormOverviewResponse(row.Id, row.ActiveName!, row.Prefix, row.RecordCount ?? 0,
            LastRecordOf(row), AsUtc(row.DeactivatedAtUtc))
        {
            AppOnly = row.AppOnly,
            CanLoad = row.CanLoad,
            Pending = row.Pending,
        });
    }

    // Los activos y los dados de baja (E17), en una sola consulta agrupada por la baja de la fila de estado; lo borrado no cuenta.
    public async Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var counts = await (from form in context.Set<FormDefinition>().AsNoTracking().Where(row => row.TenantId == tenantId)
                            join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                                on form.Id equals state.DefinitionId into stateGroup
                            from state in stateGroup.DefaultIfEmpty()
                            group form by state != null && state.DeactivatedAtUtc != null into byDeactivation
                            select new { Deactivated = byDeactivation.Key, Count = byDeactivation.Count() }).ToListAsync(ct);
        return new FormFilterCountsResponse(
            counts.Where(row => !row.Deactivated).Sum(row => row.Count),
            counts.Where(row => row.Deactivated).Sum(row => row.Count));
    }

    public async Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var row = await FindHeaderAndStateAsync(tenantId, formId, ct);
        if (row is null) return null;

        FormStoredActiveVersionRow? activeVersion = null;
        if (row.ActiveVersionId is { } activeVersionId)
        {
            var versions = await LoadActiveVersionsAsync(tenantId, [activeVersionId], ct);
            activeVersion = versions.GetValueOrDefault(activeVersionId);
        }

        var latestPublication = await QueryPublications(tenantId, formId, publicationId: null).FirstOrDefaultAsync(ct);

        return new FormStoredDetailRow(
            row.Id,
            row.Name,
            row.Prefix,
            row.PrefixLocked,
            row.Audience,
            row.Draft,
            activeVersion,
            latestPublication,
            AsUtc(row.ModifiedAtUtc),
            row.ModifiedBy,
            row.Version,
            AsUtc(row.DeactivatedAtUtc),
            row.DeactivatedByUserId,
            row.LastRecordNumber)
        {
            Icon = row.Icon,
            SourceTemplateId = row.SourceTemplateId,
            SourceTemplateVersion = row.SourceTemplateVersion,
            OfferWhen = row.OfferWhen,
            AutoLoad = row.AutoLoad,
        };
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListNamesAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) =>
        (await ListActionReferencesAsync(formIds, ct)).ToDictionary(pair => pair.Key, pair => pair.Value.Name);

    public async Task<IReadOnlyDictionary<Guid, FormActionReferenceRow>> ListActionReferencesAsync(IReadOnlyCollection<Guid> formIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        Guid[] ids = [.. formIds.Distinct()];
        if (ids.Length == 0) return new Dictionary<Guid, FormActionReferenceRow>();
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<FormDefinition>().AsNoTracking()
            .Where(form => form.TenantId == tenantId && ids.Contains(form.Id))
            .Select(form => new FormActionReferenceRow(form.Id, form.Name, form.Version))
            .ToDictionaryAsync(form => form.Id, ct);
    }

    // El prefijo de un formulario borrado sigue reservado (E17): las dos lecturas del prefijo ven también los borrados, como el
    // índice único, que no se filtra.
    public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormDefinition>().IgnoreQueryFilters(["SoftDelete"]).AsNoTracking()
            .AnyAsync(form => form.TenantId == tenantId && form.Prefix == prefix
                && (excludedFormId == null || form.Id != excludedFormId), ct);
    }

    public async Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var prefixes = await context.Set<FormDefinition>().IgnoreQueryFilters(["SoftDelete"]).AsNoTracking()
            .Where(form => form.TenantId == tenantId)
            .Select(form => form.Prefix)
            .ToListAsync(ct);
        return prefixes.ToHashSet(StringComparer.Ordinal);
    }

    public async Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var ids = await context.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT (q ->> 'fieldId')::uuid AS "Value"
            FROM tenant."FormVersions" AS v,
                 jsonb_array_elements(v."Questions") AS q
            WHERE v."TenantId" = {tenantId} AND v."DefinitionId" = {formId}
            """).ToListAsync(ct);
        return ids.ToHashSet();
    }

    public async Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct)
    {
        // Por la definición: uno borrado o inexistente no tiene versiones que preguntarle al canal.
        var tenantId = tenantContext.RequiredTenantId;
        return await (from form in context.Set<FormDefinition>().AsNoTracking()
                      where form.TenantId == tenantId && form.Id == formId
                      join version in context.Set<FormVersion>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on form.Id equals version.DefinitionId
                      select version.Id).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormVersionOfFormRow>> ListVersionsOfFormsAsync(IReadOnlyCollection<Guid> formIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        Guid[] ids = [.. formIds.Distinct()];
        if (ids.Length == 0) return [];
        // Por la definición, como ListVersionIdsAsync: lo borrado sale por el filtro SoftDelete.
        var tenantId = tenantContext.RequiredTenantId;
        return await (from form in context.Set<FormDefinition>().AsNoTracking()
                      where form.TenantId == tenantId && ids.Contains(form.Id)
                      join version in context.Set<FormVersion>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on form.Id equals version.DefinitionId
                      select new FormVersionOfFormRow(form.Id, version.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        Guid[] ids = [.. versionIds.Distinct()];
        if (ids.Length == 0) return [];
        return await Usages(context.Set<FormVersion>().Where(version => ids.Contains(version.Id))).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(Guid formId, Guid? after, int limit, CancellationToken ct)
    {
        var versions = context.Set<FormVersion>().Where(version => version.DefinitionId == formId);
        if (after is { } last) versions = versions.Where(version => version.Id.CompareTo(last) > 0);
        return await Usages(versions).Take(limit).ToListAsync(ct);
    }

    /// <summary>
    /// Si cada una de esas versiones se sigue usando, por id. Sin el filtro SoftDelete: todas las de un formulario borrado ya no se usan.
    /// La publicación abierta usa el índice único parcial.
    /// </summary>
    private IQueryable<FormVersionUsageRow> Usages(IQueryable<FormVersion> versions)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return from version in versions.AsNoTracking()
               where version.TenantId == tenantId
               join form in context.Set<FormDefinition>().IgnoreQueryFilters(["SoftDelete"]).AsNoTracking()
                       .Where(row => row.TenantId == tenantId)
                   on version.DefinitionId equals form.Id
               join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on form.Id equals state.DefinitionId
               orderby version.Id
               select new FormVersionUsageRow(
                   version.Id,
                   state.ActiveVersionId,
                   state.DeactivatedAtUtc,
                   form.IsDeleted,
                   context.Set<FormPublication>().Any(publication => publication.TenantId == tenantId
                       && publication.DefinitionId == form.Id
                       && publication.State != FormPublicationState.Published
                       && publication.State != FormPublicationState.Failed));
    }

    public Task<bool> IsCatalogPublishedAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormCatalogUsageReference>().AsNoTracking().AnyAsync(reference =>
            reference.TenantId == tenantId && reference.CatalogId == catalogId && reference.IsActiveVersion, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogIds);
        if (catalogIds.Count == 0) return new Dictionary<Guid, int>();

        var tenantId = tenantContext.RequiredTenantId;
        var wanted = catalogIds.Distinct().ToArray();
        var forms = context.Set<FormCatalogUsageReference>().AsNoTracking()
            .Where(reference => reference.TenantId == tenantId && wanted.Contains(reference.CatalogId))
            .Select(reference => new { reference.CatalogId, reference.FormId })
            .Distinct();
        return await forms.GroupBy(reference => reference.CatalogId)
            .Select(group => new { CatalogId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.CatalogId, row => row.Count, ct);
    }

    public Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        var usedFormIds = FormsUsingCatalog(tenantId, catalogId);
        return context.Set<FormDefinition>().AsNoTracking()
            .Where(form => form.TenantId == tenantId && usedFormIds.Contains(form.Id))
            .ApplySearch(request.Search, form => form.Name)
            .ApplySort(SortDescriptor.Parse(request.Sort), UsedBySort, DefaultSort, form => form.Id)
            .Select(form => new FormCatalogUsedByRow(form.Id, form.Name))
            .ToPagedResultAsync(request, ct);
    }

    public async Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId,
        IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages, CancellationToken ct = default)
    {
        if (maxPerField <= 0 || fieldIds is { Count: 0 }) return [];

        var tenantId = tenantContext.RequiredTenantId;
        var everyField = fieldIds is null;
        Guid[] wanted = [.. (fieldIds ?? []).Distinct()];
        // Primero filtros y cálculos. Para otros usos repetidos en las dos versiones se conserva el borrador.
        var rows = await context.Database.SqlQuery<CatalogFieldUsageProjection>($"""
            SELECT fields.field_id AS "CatalogFieldId", picked."FormId", picked."FormName", picked."FieldId",
                   picked."QuestionLabel", picked."IsActiveVersion", kind.by_filter AS "ByFilter",
                   kind.by_calculation AS "ByCalculation"
            FROM (
                SELECT requested.field_id FROM unnest({wanted}::uuid[]) AS requested(field_id)
                UNION ALL
                SELECT DISTINCT r."CatalogFieldId" FROM tenant."FormCatalogFieldReferences" AS r
                WHERE {everyField} AND r."TenantId" = {tenantId} AND r."CatalogId" = {catalogId}
            ) AS fields
            CROSS JOIN (VALUES (true, false), (false, true), (false, false)) AS kind(by_filter, by_calculation)
            CROSS JOIN LATERAL (
                SELECT r."FormId", d."Name" AS "FormName", r."QuestionFieldId" AS "FieldId",
                       r."QuestionLabel", r."QuestionPosition", r."IsActiveVersion"
                FROM tenant."FormCatalogFieldReferences" AS r
                INNER JOIN tenant."FormDefinitions" AS d ON d."TenantId" = r."TenantId" AND d."Id" = r."FormId"
                WHERE r."TenantId" = {tenantId} AND r."CatalogId" = {catalogId} AND r."CatalogFieldId" = fields.field_id
                  AND r."ByFilter" = kind.by_filter AND r."ByCalculation" = kind.by_calculation AND NOT d."IsDeleted"
                  AND (kind.by_filter OR NOT r."IsActiveVersion" OR NOT EXISTS (
                      SELECT 1 FROM tenant."FormCatalogFieldReferences" AS draft
                      WHERE draft."TenantId" = r."TenantId" AND draft."CatalogId" = r."CatalogId"
                        AND draft."CatalogFieldId" = r."CatalogFieldId" AND NOT draft."ByFilter"
                        AND draft."ByCalculation" = r."ByCalculation"
                        AND draft."FormId" = r."FormId" AND draft."QuestionFieldId" = r."QuestionFieldId"
                        AND draft."IsActiveVersion" = false
                  ))
                ORDER BY d."Name", r."FormId", r."IsActiveVersion", r."QuestionPosition", r."QuestionFieldId"
                LIMIT {maxPerField}
            ) AS picked
            ORDER BY kind.by_filter DESC, kind.by_calculation DESC, fields.field_id, picked."FormName", picked."FormId", picked."IsActiveVersion",
                     picked."QuestionPosition", picked."FieldId"
            """).ToListAsync(ct);
        return [.. rows.Select(row => new FormCatalogFieldUsageRow(row.CatalogFieldId, new FormCatalogFieldUsage(row.FormId, row.FormName,
            row.FieldId, row.QuestionLabel, row.IsActiveVersion ? FormCatalogFieldUsageVersion.Active : FormCatalogFieldUsageVersion.Draft),
            row.ByFilter, row.ByCalculation))];
    }

    public async Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId,
        IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] wanted = [.. itemIds.Distinct()];
        return await context.Database.SqlQuery<Guid>($"""
            SELECT probe.item_id AS "Value"
            FROM unnest({wanted}) AS probe(item_id)
            WHERE EXISTS (
                SELECT 1 FROM tenant."FormRecordValues" AS v
                WHERE v."TenantId" = {tenantId} AND v."CatalogId" = {catalogId} AND v."ChoiceId" = probe.item_id
                UNION ALL
                SELECT 1 FROM tenant."FormRecordRowValues" AS v
                WHERE v."TenantId" = {tenantId} AND v."CatalogId" = {catalogId} AND v."ChoiceId" = probe.item_id
            )
            """).ToListAsync(ct);
    }

    // El valor de un filtro fijo de un campo «De un catálogo» es la identidad de la opción, como la escribe FormRecipientFilter
    // (recipientFilters[].value, E16): solo cuenta si el campo de la pregunta toma sus valores de este catálogo.
    public async Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByFiltersAsync(Guid catalogId,
        IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var catalogText = catalogId.ToString("D");
        Guid[] distinct = [.. itemIds.Distinct()];
        string[] wanted = [.. distinct.Select(id => id.ToString("D"))];
        var byRecipientFilters = await context.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT used.value::uuid AS "Value"
            FROM (
                SELECT lower(btrim(q ->> 'catalogId')) AS question_catalog, lower(btrim(f ->> 'fieldId')) AS field_id,
                       lower(btrim(f ->> 'value')) AS value
                FROM tenant."FormDefinitions" AS d
                CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                    THEN d."Draft" -> 'questions' ELSE '[]'::jsonb END) AS q
                CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(q -> 'recipientFilters') = 'array'
                    THEN q -> 'recipientFilters' ELSE '[]'::jsonb END) AS f
                WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted" AND lower(f ->> 'mode') = 'fixed'
                  AND lower(btrim(f ->> 'value')) = ANY({wanted}::text[])
                UNION
                SELECT lower(btrim(q ->> 'catalogId')), lower(btrim(f ->> 'fieldId')), lower(btrim(f ->> 'value'))
                FROM tenant."FormDefinitions" AS d
                INNER JOIN tenant."FormDefinitionStates" AS s ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id"
                INNER JOIN tenant."FormVersions" AS v ON v."TenantId" = s."TenantId" AND v."Id" = s."ActiveVersionId"
                CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(v."Questions") = 'array'
                    THEN v."Questions" ELSE '[]'::jsonb END) AS q
                CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(q -> 'recipientFilters') = 'array'
                    THEN q -> 'recipientFilters' ELSE '[]'::jsonb END) AS f
                WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted" AND lower(f ->> 'mode') = 'fixed'
                  AND lower(btrim(f ->> 'value')) = ANY({wanted}::text[])
            ) AS used
            INNER JOIN tenant."FormCatalogs" AS c ON c."TenantId" = {tenantId} AND c."Id"::text = used.question_catalog
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(c."FieldsJson") = 'array'
                THEN c."FieldsJson" ELSE '[]'::jsonb END) AS field
            WHERE lower(field ->> 'id') = used.field_id AND lower(field ->> 'sourceCatalogId') = {catalogText}
            """).ToListAsync(ct);
        var byConditions = await ListCatalogItemsUsedByConditionsAsync(tenantId, catalogId, distinct, ct);
        return [.. byRecipientFilters.Union(byConditions)];
    }

    private async Task<List<Guid>> ListCatalogItemsUsedByConditionsAsync(Guid tenantId, Guid catalogId,
        Guid[] itemIds, CancellationToken ct) => await context.Database.SqlQuery<Guid>($"""
        SELECT DISTINCT selected.id AS "Value"
        FROM tenant."FormCatalogReferences" AS reference
        INNER JOIN tenant."FormDefinitions" AS d ON d."TenantId" = reference."TenantId" AND d."Id" = reference."FormId"
        LEFT JOIN tenant."FormDefinitionStates" AS state ON reference."IsActiveVersion"
            AND state."TenantId" = reference."TenantId" AND state."DefinitionId" = reference."FormId"
        LEFT JOIN tenant."FormVersions" AS version ON version."TenantId" = state."TenantId"
            AND version."DefinitionId" = state."DefinitionId" AND version."Id" = state."ActiveVersionId"
        CROSS JOIN LATERAL (SELECT CASE WHEN reference."IsActiveVersion" THEN version."Questions"
            ELSE d."Draft" -> 'questions' END AS questions) AS source
        CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(source.questions) = 'array'
            THEN source.questions ELSE '[]'::jsonb END) AS question(value)
        CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(question.value -> 'visibleIf') = 'array'
            THEN question.value -> 'visibleIf' ELSE '[]'::jsonb END) AS condition(value)
        CROSS JOIN LATERAL jsonb_array_elements_text(CASE WHEN jsonb_typeof(condition.value -> 'values') = 'array'
            THEN condition.value -> 'values' ELSE '[]'::jsonb END) AS choice(value)
        CROSS JOIN LATERAL (SELECT tenant.form_catalog_reference_uuid(choice.value) AS id) AS selected
        WHERE reference."TenantId" = {tenantId} AND reference."CatalogId" = {catalogId} AND NOT d."IsDeleted"
            AND condition.value ->> 'operator' IN ('in', 'anyOf') AND selected.id = ANY({itemIds})
            AND EXISTS (
                SELECT 1 FROM jsonb_array_elements(CASE WHEN jsonb_typeof(source.questions) = 'array'
                    THEN source.questions ELSE '[]'::jsonb END) AS referenced(value)
                WHERE referenced.value ->> 'fieldId' = condition.value ->> 'fieldId'
                    AND tenant.form_catalog_reference_uuid(referenced.value ->> 'catalogId') = {catalogId}
            )
        """).ToListAsync(ct);

    public Task<bool> ExistsAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormDefinition>().AsNoTracking()
            .AnyAsync(form => form.TenantId == tenantId && form.Id == formId, ct);
    }

    public async Task<FormPublicationCheckContextRow?> FindPublicationCheckContextAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var row = await FindHeaderAndStateAsync(tenantId, formId, ct);
        if (row is null) return null;

        var lastVersionNumber = await context.Set<FormVersion>().AsNoTracking()
            .Where(version => version.TenantId == tenantId && version.DefinitionId == formId)
            .Select(version => (int?)version.Number)
            .MaxAsync(ct) ?? 0;

        var openPublicationId = await context.Set<FormPublication>().AsNoTracking()
            .Where(publication => publication.TenantId == tenantId && publication.DefinitionId == formId
                && publication.State != FormPublicationState.Published && publication.State != FormPublicationState.Failed)
            .Select(publication => (Guid?)publication.Id)
            .SingleOrDefaultAsync(ct);

        FormStoredVersionSnapshotRow? activeVersion = null;
        if (row.ActiveVersionId is { } activeId)
        {
            activeVersion = await context.Set<FormVersion>().AsNoTracking()
                .Where(version => version.TenantId == tenantId && version.Id == activeId)
                .Select(version => new FormStoredVersionSnapshotRow(
                    version.Id,
                    version.Number,
                    version.QuestionsJson,
                    version.TitlesJson,
                    version.ContentHash,
                    version.AppOnly))
                .SingleOrDefaultAsync(ct);
        }

        return new FormPublicationCheckContextRow(row.Id, row.Name, row.Prefix, row.Draft, lastVersionNumber, openPublicationId, activeVersion,
            row.DeactivatedAtUtc is not null, row.LastRecordNumber);
    }

    public Task<FormStoredPublicationRow?> FindPublicationAsync(Guid formId, Guid publicationId, CancellationToken ct) =>
        QueryPublications(tenantContext.RequiredTenantId, formId, publicationId).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FormFailedPublicationRow>> ListFailedPublicationsAsync(int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await (from publication in context.Set<FormPublication>().AsNoTracking()
                          where publication.TenantId == tenantId && publication.State == FormPublicationState.Failed
                          join form in context.Set<FormDefinition>().AsNoTracking().Where(item => item.TenantId == tenantId)
                              on publication.DefinitionId equals form.Id
                          join version in context.Set<FormVersion>().AsNoTracking().Where(item => item.TenantId == tenantId)
                              on publication.VersionId equals version.Id
                          let failedAtUtc = publication.CompletedAtUtc ?? publication.RequestedAtUtc
                          orderby failedAtUtc descending, publication.Id descending
                          select new
                          {
                              publication.Id,
                              FormId = form.Id,
                              FormName = form.Name,
                              VersionNumber = version.Number,
                              FailedAtUtc = failedAtUtc,
                          }).Take(limit).ToListAsync(ct);

        return [.. rows.Select(row => new FormFailedPublicationRow(row.Id, row.FormId, row.FormName, row.VersionNumber, AsUtc(row.FailedAtUtc)))];
    }

    public Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return (from version in context.Set<FormVersion>().AsNoTracking()
                where version.TenantId == tenantId && version.DefinitionId == formId && version.Id == versionId
                join form in context.Set<FormDefinition>().AsNoTracking().Where(item => item.TenantId == tenantId)
                    on version.DefinitionId equals form.Id
                join publication in context.Set<FormPublication>().AsNoTracking().Where(item => item.TenantId == tenantId)
                    on version.Id equals publication.VersionId
                where publication.State == FormPublicationState.Published
                select new FormStoredPublishedVersionRow(
                    form.Id,
                    version.Id,
                    version.Number,
                    form.Prefix,
                    version.Name,
                    version.Audience,
                    version.SubmitLabel,
                    version.QuestionsJson,
                    version.TitlesJson,
                    version.ContentHash,
                    version.MaxFileBytes,
                    version.AppOnly,
                    version.PublishedWithoutNumber)
                { ReadingJson = version.ReadingJson }).SingleOrDefaultAsync(ct);
    }

    public async Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(
        IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audiences);
        ArgumentNullException.ThrowIfNull(page);
        if (audiences.Count == 0) return PagedResult.Empty<FormStoredPublishedVersionRow>(page);

        FormAudience[] allowed = [.. audiences.Distinct()];
        return await FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => allowed.Contains(row.Version.Audience))
            .ApplySearch(page.Search, row => row.Form.Name)
            .OrderBy(row => row.Form.Name).ThenBy(row => row.Form.Id)
            .Select(AvailableVersionRow)
            .ToPagedResultAsync(page, ct);
    }

    public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(
        Guid? formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audiences);
        if (audiences.Count == 0 || formId == Guid.Empty || versionId == Guid.Empty)
        {
            return Task.FromResult<FormStoredPublishedVersionRow?>(null);
        }

        FormAudience[] allowed = [.. audiences.Distinct()];
        return FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => (formId == null || row.Form.Id == formId) && row.Version.Id == versionId && allowed.Contains(row.Version.Audience))
            .Select(AvailableVersionRow)
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<FormAppOnlyNameRow>> ListAppOnlyNamesAsync(
        IReadOnlyCollection<FormAudience> audiences, Guid? formId, int take, CancellationToken ct)
    {
        FormAudience[] allowed = [.. audiences.Distinct()];
        return await FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => (formId == null || row.Form.Id == formId) && row.Version.AppOnly && allowed.Contains(row.Version.Audience))
            .OrderBy(row => row.Form.Id).Take(take)
            .Select(row => new FormAppOnlyNameRow(row.Form.Id, row.Version.Name)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<FormStoredPublishedVersionRow>> ListOfferCandidateVersionsAsync(
        IReadOnlyCollection<FormAudience> audiences, FormOfferCandidateCursor? after, int take, CancellationToken ct)
    {
        var allowed = audiences.ToArray();
        var rows = OfferCandidateRows().Where(row => allowed.Contains(row.Version.Audience));
        return await CandidatePage(rows, after, take)
            .Select(AvailableVersionRow).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<FormDocumentCandidateRow>> ListDocumentCandidateVersionsAsync(
        IReadOnlyCollection<FormAudience> audiences, FormOfferCandidateCursor? after, int take, CancellationToken ct, Guid? definitionId = null)
    {
        var rows = FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => row.Version.ReadingJson != null && audiences.Contains(row.Version.Audience) &&
                (definitionId == null || row.Form.Id == definitionId.Value));
        var versions = await CandidatePage(rows, after, take)
            .Select(row => new
            {
                row.Version.ReadingJson,
                Version = new FormStoredPublishedVersionRow(row.Form.Id, row.Version.Id, row.Version.Number, row.Form.Prefix,
                    row.Version.Name, row.Version.Audience, row.Version.SubmitLabel, row.Version.QuestionsJson, row.Version.TitlesJson,
                    row.Version.ContentHash, row.Version.MaxFileBytes, row.Version.AppOnly, row.Version.PublishedWithoutNumber)
                { Icon = row.Form.Icon },
            }).ToArrayAsync(ct);
        return [.. versions.Select(row => new FormDocumentCandidateRow(row.Version, FormReading.Read(row.ReadingJson)!))];
    }

    private static IQueryable<FormAvailabilityQueryFilters.FormAvailableRow> CandidatePage(
        IQueryable<FormAvailabilityQueryFilters.FormAvailableRow> rows, FormOfferCandidateCursor? after, int take)
    {
        if (after is not null)
            rows = rows.Where(row => row.Version.Name.CompareTo(after.Name) > 0
                || row.Version.Name == after.Name && row.Form.Id.CompareTo(after.DefinitionId) > 0);
        return rows.OrderBy(row => row.Version.Name).ThenBy(row => row.Form.Id).Take(take);
    }

    public Task<PagedResult<FormOfferOptionRow>> ListOfferFormOptionsAsync(PagedRequest page, CancellationToken ct) =>
        OfferCandidateRows().ApplySearch(page.Search, row => row.Version.Name)
            .OrderBy(row => row.Version.Name).ThenBy(row => row.Form.Id)
            .Select(row => new FormOfferOptionRow(row.Form.Id, row.Version.Name, row.Version.Audience))
            .ToPagedResultAsync(page, ct);

    async Task<PagedResult<ConversationAgentFormOptionRow>> IConversationAgentFormReader.ListAsync(
        PagedRequest page, ConversationCaseAudience? audience, CancellationToken ct)
    {
        if (!await IsOfferingAvailableAsync(ct)) return PagedResult.Empty<ConversationAgentFormOptionRow>(page);
        var offered = OfferCandidateRows();
        if (audience is { } required)
            offered = offered.Where(row => row.Version.Audience == FormAudience.Both
                || required == ConversationCaseAudience.Customers && row.Version.Audience == FormAudience.Customers
                || required == ConversationCaseAudience.Internal && row.Version.Audience == FormAudience.Employees);
        var rows = await offered.ApplySearch(page.Search, row => row.Version.Name)
            .OrderBy(row => row.Version.Name).ThenBy(row => row.Form.Id)
            .Select(row => new FormOfferOptionRow(row.Form.Id, row.Version.Name, row.Version.Audience))
            .ToPagedResultAsync(page, ct);
        return rows.Map(ToAgentOption);
    }

    async Task<IReadOnlyList<ConversationAgentFormOptionRow>> IConversationAgentFormReader.ListByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0 || !await IsOfferingAvailableAsync(ct)) return [];
        var rows = await OfferCandidateRows().Where(row => ids.Contains(row.Form.Id))
            .Select(row => new FormOfferOptionRow(row.Form.Id, row.Version.Name, row.Version.Audience)).ToArrayAsync(ct);
        return rows.Select(ToAgentOption).ToArray();
    }

    private Task<bool> IsOfferingAvailableAsync(CancellationToken ct) =>
        moduleAvailability is not null && tenantContext.TenantId is { } id
            ? moduleAvailability.IsBusinessModuleEnabledAsync(id, "forms", ct) : Task.FromResult(false);

    private static ConversationAgentFormOptionRow ToAgentOption(FormOfferOptionRow row) =>
        new(row.Id, row.Name, row.Audience switch
        {
            FormAudience.Customers => StructuredFormAudience.Customers,
            FormAudience.Employees => StructuredFormAudience.Employees,
            _ => StructuredFormAudience.Both,
        });

    private IQueryable<FormAvailabilityQueryFilters.FormAvailableRow> OfferCandidateRows() =>
        FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => row.Form.OfferWhen != null && !row.Version.AppOnly && !row.Version.PublishedWithoutNumber);

    public async Task<IReadOnlyList<Guid>> ListAvailableSuggestionVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
        await FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => !row.Version.AppOnly && !row.Version.PublishedWithoutNumber && versionIds.Contains(row.Version.Id))
            .Select(row => row.Version.Id).ToArrayAsync(ct);

    public Task<bool> ExistsReplacementSuggestionVersionAsync(Guid definitionId, Guid versionId, IReadOnlyCollection<FormAudience> audiences,
        CancellationToken ct) => FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
        .AnyAsync(row => row.Form.Id == definitionId && row.Version.Id != versionId && !row.Version.AppOnly &&
            !row.Version.PublishedWithoutNumber && audiences.Contains(row.Version.Audience), ct);

    private IQueryable<Guid> FormsUsingCatalog(Guid tenantId, Guid catalogId) =>
        context.Set<FormCatalogUsageReference>().AsNoTracking()
            .Where(reference => reference.TenantId == tenantId && reference.CatalogId == catalogId)
            .Select(reference => reference.FormId);

    // Los filtros de la lista y de overview, en una sola función (E15, B10, precisión 3): los formularios de la organización activa,
    // con la búsqueda sobre el nombre que muestra cada ruta, el estado pedido y, en la misma consulta paginada, la última respuesta
    // vigente. La lista busca por el nombre del borrador; overview, por el de
    // la versión activa, y trae solo los publicados: con su búsqueda, la versión activa queda solo si su nombre coincide. Ese nombre
    // no tiene índice trigram: una organización tiene pocos formularios, como dice la precisión 3 de sus órdenes.
    private IQueryable<FormSortRow> ListRows(Guid tenantId, string? search, FormStatusFilter? status, FormApprovalViewer? viewer,
        bool overview, Guid? folderId = null, bool withoutFolder = false)
    {
        var definitions = FormFolderQueryFilters.FilterForms(
            context, tenantId, context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId),
            folderId, withoutFolder);
        var versions = context.Set<FormVersion>().AsNoTracking().Where(version => version.TenantId == tenantId);
        if (overview) versions = versions.ApplySearch(search, version => version.Name);
        else definitions = definitions.ApplySearch(search, form => form.Name);

        var current = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && record.SupersededAtUtc == null && record.VoidedAtUtc == null);
        var latestFirst = current.OrderByDescending(record => record.Number);
        var approvalRows = viewer is null ? context.Set<FormApprovalTask>().Where(_ => false)
            : FormApprovalQueryFilters.Pending(context, tenantId, viewer);
        var rows = from form in definitions
                   join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                       on form.Id equals state.DefinitionId into stateGroup
                   from state in stateGroup.DefaultIfEmpty()
                   join version in versions on state.ActiveVersionId equals version.Id into versionGroup
                   from version in versionGroup.DefaultIfEmpty()
                   join counts in QuestionCounts(tenantId) on form.Id equals counts.Id
                   select new FormSortRow
                   {
                       Id = form.Id,
                       Name = form.Name,
                       Icon = form.Icon,
                       ActiveName = version != null ? version.Name : null,
                       Prefix = form.Prefix,
                       Audience = form.Audience,
                       AppOnly = version != null ? version.AppOnly : form.AppOnly,
                       CanLoad = version != null && state.DeactivatedAtUtc == null
                           && (version.Audience == FormAudience.Employees || version.Audience == FormAudience.Both),
                       Status = state != null && state.ActiveVersionId != null ? FormStatus.Published : FormStatus.Draft,
                       StatusRank = state != null && state.DeactivatedAtUtc != null ? 2
                           : state != null && state.ActiveVersionId != null ? 0 : 1,
                       DeactivatedAtUtc = state != null ? state.DeactivatedAtUtc : null,
                       QuestionCount = counts.QuestionCount,
                       UpdatedAtUtc = form.ModifiedAtUtc ?? form.CreatedAtUtc,
                       ActiveVersionId = state != null ? state.ActiveVersionId : null,
                       HasRecords = state != null && state.LastRecordNumber > 0,
                       RecordCount = current.Any(record => record.DefinitionId == form.Id)
                           ? current.Count(record => record.DefinitionId == form.Id) : null,
                       // Subconsultas por formulario: COUNT de la página no necesita leer respuestas ni ordenar toda la organización.
                       LastRecordNumber = latestFirst.Where(record => record.DefinitionId == form.Id)
                           .Select(record => (int?)record.Number).FirstOrDefault(),
                       LastRecordId = latestFirst.Where(record => record.DefinitionId == form.Id)
                           .Select(record => (Guid?)record.Id).FirstOrDefault(),
                       LastRecordAtUtc = latestFirst.Where(record => record.DefinitionId == form.Id)
                           .Select(record => (DateTime?)record.SubmittedAtUtc).FirstOrDefault(),
                       Pending = viewer != null ? approvalRows.Count(task => task.DefinitionId == form.Id) : null,
                   };

        // «Todos» son los activos: publicados y borradores; los dados de baja tienen su propio filtro (E17).
        if (overview) rows = rows.Where(row => row.ActiveName != null);
        return ApplyStatusFilter(rows, status);
    }

    private static IQueryable<FormSortRow> ApplyStatusFilter(IQueryable<FormSortRow> rows, FormStatusFilter? status) =>
        status switch
        {
            FormStatusFilter.Published => rows.Where(row => row.DeactivatedAtUtc == null && row.ActiveVersionId != null),
            FormStatusFilter.Drafts => rows.Where(row => row.DeactivatedAtUtc == null && row.ActiveVersionId == null),
            FormStatusFilter.Deactivated => rows.Where(row => row.DeactivatedAtUtc != null),
            FormStatusFilter.PendingApproval => rows.Where(row => row.Pending > 0),
            _ => rows.Where(row => row.DeactivatedAtUtc == null),
        };

    private static FormLastRecordSummaryResponse? LastRecordOf(FormSortRow row) =>
        row is { LastRecordId: { } id, LastRecordNumber: { } number, LastRecordAtUtc: { } submittedAtUtc }
            ? new FormLastRecordSummaryResponse(id, FormRecord.FormatDisplayNumber(row.Prefix, number), AsUtc(submittedAtUtc))
            : null;

    private IQueryable<QuestionCountProjection> QuestionCounts(Guid tenantId) =>
        context.Database.SqlQuery<QuestionCountProjection>($"""
            SELECT
                d."Id" AS "Id",
                CASE
                    WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                        THEN jsonb_array_length(d."Draft" -> 'questions')
                    ELSE 0
                END AS "QuestionCount"
            FROM tenant."FormDefinitions" AS d
            WHERE d."TenantId" = {tenantId}
            """);

    private async Task<Dictionary<Guid, FormStoredActiveVersionRow>> LoadActiveVersionsAsync(Guid tenantId, Guid[] versionIds,
        CancellationToken ct)
    {
        if (versionIds.Length == 0) return [];
        var rows = await (from version in context.Set<FormVersion>().AsNoTracking()
                          where version.TenantId == tenantId && versionIds.Contains(version.Id)
                          join publication in context.Set<FormPublication>().AsNoTracking().Where(item => item.TenantId == tenantId)
                              on version.Id equals publication.VersionId into pubGroup
                          from publication in pubGroup.DefaultIfEmpty()
                          select new
                          {
                              version.Id,
                              version.Number,
                              version.AppOnly,
                              version.Audience,
                              PublishedAtUtc = publication != null && publication.CompletedAtUtc != null
                                  ? publication.CompletedAtUtc.Value
                                  : version.CreatedAtUtc,
                              version.PublishedWithoutNumber,
                          }).ToListAsync(ct);

        return rows.ToDictionary(row => row.Id,
            row => new FormStoredActiveVersionRow(row.Id, row.Number, AsUtc(row.PublishedAtUtc), row.AppOnly)
            {
                Audience = row.Audience,
                PublishedWithoutNumber = row.PublishedWithoutNumber,
            });
    }

    private async Task<Dictionary<Guid, FormSummaryPublicationResponse>> LoadLatestSummaryPublicationsAsync(Guid tenantId,
        Guid[] formIds, CancellationToken ct)
    {
        var rows = await context.Database.SqlQuery<LatestPublicationProjection>($"""
            SELECT DISTINCT ON (p."DefinitionId")
                p."DefinitionId" AS "DefinitionId",
                p."State" AS "State",
                v."Number" AS "VersionNumber"
            FROM tenant."FormPublications" AS p
            INNER JOIN tenant."FormVersions" AS v
                ON v."TenantId" = p."TenantId" AND v."Id" = p."VersionId"
            WHERE p."TenantId" = {tenantId} AND p."DefinitionId" = ANY({formIds})
            ORDER BY p."DefinitionId", p."RequestedAtUtc" DESC, p."Id" DESC
            """).ToListAsync(ct);

        return rows.ToDictionary(
            row => row.DefinitionId,
            row => new FormSummaryPublicationResponse(Enum.Parse<FormPublicationState>(row.State), row.VersionNumber));
    }

    private Task<FormHeaderAndStateProjection?> FindHeaderAndStateAsync(Guid tenantId, Guid formId, CancellationToken ct) =>
        (from form in context.Set<FormDefinition>().AsNoTracking()
         where form.TenantId == tenantId && form.Id == formId
         join state in context.Set<FormDefinitionState>().AsNoTracking().Where(item => item.TenantId == tenantId)
             on form.Id equals state.DefinitionId into stateGroup
         from state in stateGroup.DefaultIfEmpty()
         select new FormHeaderAndStateProjection(
             form.Id,
             form.Name,
             form.Prefix,
             form.Audience,
             form.Draft,
             form.ModifiedAtUtc ?? form.CreatedAtUtc,
             form.ModifiedBy ?? form.CreatedBy,
             form.Version,
             state != null && state.PrefixLockedAtUtc != null,
             state != null ? state.ActiveVersionId : null,
             state != null ? state.DeactivatedAtUtc : null,
             state != null ? state.DeactivatedByUserId : null,
             state != null && state.LastRecordNumber > 0,
             state != null ? state.LastRecordNumber : 0,
             form.SourceTemplateId,
             form.SourceTemplateVersion,
             form.OfferWhen,
             form.AutoLoad,
             form.Icon)).SingleOrDefaultAsync(ct);

    private IQueryable<FormStoredPublicationRow> QueryPublications(Guid tenantId, Guid formId, Guid? publicationId) =>
        from publication in context.Set<FormPublication>().AsNoTracking()
        where publication.TenantId == tenantId && publication.DefinitionId == formId
            && (publicationId == null || publication.Id == publicationId)
        join version in context.Set<FormVersion>().AsNoTracking().Where(item => item.TenantId == tenantId)
            on publication.VersionId equals version.Id
        orderby publication.RequestedAtUtc descending, publication.Id descending
        select new FormStoredPublicationRow(
            publication.Id,
            publication.State,
            version.Number,
            publication.FlowName,
            publication.ErrorCode,
            publication.Issues,
            publication.RequestedByUserId);

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? AsUtc(DateTime? value) => value is { } utc ? AsUtc(utc) : null;

    public async Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        var tenantId = tenantContext.RequiredTenantId;
        var trimmed = sourceKey.Trim();
        var recordId = await context.Set<FormRecord>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.SourceKey == trimmed)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct);
        if (recordId is null) return null;

        var list = await ListRecordsByIdsAsync([recordId.Value], ct);
        return list.SingleOrDefault();
    }

    public async Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recordIds);
        if (recordIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. recordIds.Distinct()];

        var headers = await (
            from record in context.Set<FormRecord>().AsNoTracking()
            where record.TenantId == tenantId && ids.Contains(record.Id)
            join definition in context.Set<FormDefinition>().AsNoTracking().Where(d => d.TenantId == tenantId)
                on record.DefinitionId equals definition.Id
            join version in context.Set<FormVersion>().AsNoTracking().Where(v => v.TenantId == tenantId)
                on record.VersionId equals version.Id
            select new
            {
                record.Id,
                record.DefinitionId,
                record.VersionId,
                VersionNumber = version.Number,
                definition.Prefix,
                FormName = version.Name,
                record.Number,
                record.SourceKey,
                record.RespondentKind,
                record.RespondentUserId,
                record.RespondentContactId,
                record.SuggestedByRecordId,
                record.SourceDocumentId,
                record.HiddenFieldIds,
                record.SubmittedAtUtc,
                version.QuestionsJson,
            }).ToListAsync(ct);

        if (headers.Count == 0) return [];

        Guid[] foundIds = [.. headers.Select(h => h.Id)];
        var values = await context.Set<FormRecordValue>().AsNoTracking()
            .Where(val => val.TenantId == tenantId && foundIds.Contains(val.RecordId))
            .OrderBy(val => val.RecordId)
            .ThenBy(val => val.FieldId)
            .ThenBy(val => val.Position)
            .Select(val => new FormStoredRecordValueRow(
                val.RecordId,
                val.FieldId,
                val.Position,
                val.Type,
                val.TextValue,
                val.NumberValue,
                val.DateValue,
                val.BoolValue,
                val.ChoiceId,
                val.ChoiceLabel,
                val.CatalogId,
                val.ChoiceCode,
                val.ChoiceDetail,
                val.ChoiceValue)
            { Currency = val.Currency })
            .ToListAsync(ct);

        Guid[] withRows = [.. values.Where(value => value.Type == FormQuestionType.Rows).Select(value => value.RecordId).Distinct()];
        IReadOnlyList<FormStoredRecordItemValueRow> items = withRows.Length == 0 ? [] : await context.Set<FormRecordRowValue>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && withRows.Contains(row.RecordId))
            .OrderBy(row => row.RowPosition).ThenBy(row => row.FieldId)
            .Select(row => new FormStoredRecordItemValueRow(row.BlockFieldId, row.RowPosition,
                new FormStoredRecordValueRow(row.RecordId, row.FieldId, 0, row.Type, row.TextValue, row.NumberValue,
                    row.DateValue, row.BoolValue, row.ChoiceId, row.ChoiceLabel, row.CatalogId, row.ChoiceCode,
                    row.ChoiceDetail, row.ChoiceValue)
                { Currency = row.Currency }))
            .ToListAsync(ct);
        var itemsByRecord = items.ToLookup(item => item.Value.RecordId);

        var valuesByRecord = values.GroupBy(v => v.RecordId).ToDictionary(g => g.Key, g => (IReadOnlyList<FormStoredRecordValueRow>)[.. g]);
        return
        [
            .. headers.Select(h => new FormStoredRecordSnapshotRow(
                h.Id,
                h.DefinitionId,
                h.VersionId,
                h.VersionNumber,
                h.Prefix,
                h.FormName,
                h.Number,
                h.SourceKey,
                h.RespondentKind,
                h.RespondentUserId,
                h.RespondentContactId,
                h.QuestionsJson,
                valuesByRecord.GetValueOrDefault(h.Id) ?? [])
            {
                HiddenFieldIds = h.HiddenFieldIds,
                SubmittedAtUtc = AsUtc(h.SubmittedAtUtc),
                SuggestedByRecordId = h.SuggestedByRecordId,
                SourceDocumentId = h.SourceDocumentId,
                ItemValues = [.. itemsByRecord[h.Id]],
            }),
        ];
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogIds);
        if (catalogIds.Count == 0) return new Dictionary<Guid, string>();
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. catalogIds.Distinct()];
        var rows = await context.Set<FormCatalog>().AsNoTracking()
            .Where(c => c.TenantId == tenantId && ids.Contains(c.Id))
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => r.Name);
    }

    private sealed record FormHeaderAndStateProjection(Guid Id, string Name, string Prefix, FormAudience Audience, string Draft,
        DateTime ModifiedAtUtc, Guid? ModifiedBy, uint Version, bool PrefixLocked, Guid? ActiveVersionId, DateTime? DeactivatedAtUtc,
        Guid? DeactivatedByUserId, bool HasRecords, int LastRecordNumber, Guid? SourceTemplateId, int? SourceTemplateVersion,
        string? OfferWhen, bool? AutoLoad, string? Icon);

    private sealed class FormSortRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Icon { get; init; }
        public string? ActiveName { get; init; }
        public string Prefix { get; init; } = string.Empty;
        public FormAudience Audience { get; init; }
        public bool AppOnly { get; init; }
        public bool CanLoad { get; init; }
        public FormStatus Status { get; init; }
        public int StatusRank { get; init; }
        public DateTime? DeactivatedAtUtc { get; init; }
        public int QuestionCount { get; init; }
        public DateTime UpdatedAtUtc { get; init; }
        public Guid? ActiveVersionId { get; init; }
        public bool HasRecords { get; init; }
        public int? RecordCount { get; init; }
        public int? Pending { get; init; }
        public int? LastRecordNumber { get; init; }
        public Guid? LastRecordId { get; init; }
        public DateTime? LastRecordAtUtc { get; init; }
    }

    private sealed class QuestionCountProjection
    {
        public Guid Id { get; init; }
        public int QuestionCount { get; init; }
    }

    private sealed class LatestPublicationProjection
    {
        public Guid DefinitionId { get; init; }
        public string State { get; init; } = string.Empty;
        public int VersionNumber { get; init; }
    }

    private sealed class CatalogFieldUsageProjection
    {
        public Guid CatalogFieldId { get; init; }
        public Guid FormId { get; init; }
        public string FormName { get; init; } = string.Empty;
        public Guid FieldId { get; init; }
        public string QuestionLabel { get; init; } = string.Empty;
        public bool IsActiveVersion { get; init; }
        public bool ByFilter { get; init; }
        public bool ByCalculation { get; init; }
    }
}
