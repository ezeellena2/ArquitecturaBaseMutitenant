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
internal sealed class FormReader(ApplicationDbContext context, ITenantContext tenantContext) : IFormReader
{
    // Los órdenes por las respuestas (E15, precisión 3) salen del estado y de la última respuesta: sin respuestas, la clave es null y
    // la regla común la deja al final en los dos sentidos. La cantidad es LastRecordNumber, porque las respuestas no se borran. El
    // estado ordena por su lugar en el circuito: los dados de baja, después de los activos (E17, 264).
    private static readonly SortMap<FormSortRow> Sort = new()
    {
        ["name"] = form => form.Name,
        ["questionCount"] = form => form.QuestionCount,
        ["status"] = form => form.StatusRank,
        ["updatedAtUtc"] = form => form.UpdatedAtUtc,
        [FormListSortFields.RecordCount] = form => form.LastRecordNumber,
        [FormListSortFields.LastRecordNumber] = form => form.LastRecordNumber,
        [FormListSortFields.LastRecordAtUtc] = form => form.LastRecordAtUtc,
    };

    // overview ordena por el nombre que muestra, el de la versión activa, nunca el del borrador (E15, 79).
    private static readonly SortMap<FormSortRow> OverviewSort = new()
    {
        ["name"] = form => form.ActiveName,
        [FormListSortFields.RecordCount] = form => form.LastRecordNumber,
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
            row.Version.ContentHash);

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;

        var page = await ListRows(tenantId, request.Search, request.Status, overview: false)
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
                row.LastRecordNumber ?? 0,
                LastRecordOf(row),
                // El ciclo de vida (E17): la baja y si tiene respuestas salen de la fila de estado; los envíos abiertos y el retiro los
                // suma FormListBuilder con lo que dice el canal, fuera de toda transacción.
                AsUtc(row.DeactivatedAtUtc),
                HasRecords: row.LastRecordNumber is not null,
                OpenSends: null,
                Retirement: null);
        });
    }

    public async Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        // overview solo ve lo publicado: Active son los publicados que siguen activos, y Deactivated, los dados de baja (E17).
        var status = request.Status == FormOverviewStatusFilter.Deactivated ? FormStatusFilter.Deactivated : FormStatusFilter.Published;
        var page = await ListRows(tenantContext.RequiredTenantId, request.Search, status, overview: true)
            .ApplySort(SortDescriptor.Parse(request.Sort), OverviewSort, DefaultSort, row => row.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(row => new FormOverviewResponse(row.Id, row.ActiveName!, row.Prefix, row.LastRecordNumber ?? 0,
            LastRecordOf(row), AsUtc(row.DeactivatedAtUtc)));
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
            row.LastRecordNumber);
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

        // Sin el filtro SoftDelete: todas las versiones de uno borrado ya no se usan. La publicación abierta usa el índice único parcial.
        var tenantId = tenantContext.RequiredTenantId;
        return await (from version in context.Set<FormVersion>().AsNoTracking()
                      where version.TenantId == tenantId && ids.Contains(version.Id)
                      join form in context.Set<FormDefinition>().IgnoreQueryFilters(["SoftDelete"]).AsNoTracking()
                              .Where(row => row.TenantId == tenantId)
                          on version.DefinitionId equals form.Id
                      join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on form.Id equals state.DefinitionId
                      select new FormVersionUsageRow(
                          version.Id,
                          state.ActiveVersionId,
                          state.DeactivatedAtUtc,
                          form.IsDeleted,
                          context.Set<FormPublication>().Any(publication => publication.TenantId == tenantId
                              && publication.DefinitionId == form.Id
                              && publication.State != FormPublicationState.Published
                              && publication.State != FormPublicationState.Failed)))
            .ToListAsync(ct);
    }

    // Los usos que siguen (cuántos lo usan, «Lo usan», campos, opciones y filtros) leen en SQL crudo, que no ve el filtro SoftDelete:
    // cada uno excluye a mano lo borrado (E17). Uno dado de baja sigue contando.
    public async Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogIds);
        if (catalogIds.Count == 0) return new Dictionary<Guid, int>();
        var tenantId = tenantContext.RequiredTenantId;
        string[] wanted = [.. catalogIds.Distinct().Select(id => id.ToString("D"))];
        var rows = await context.Database.SqlQuery<CatalogUsageCountProjection>($"""
            SELECT used.catalog_id::uuid AS "CatalogId", count(DISTINCT used.form_id)::int AS "Count"
            FROM (
                SELECT lower(btrim(q ->> 'catalogId')) AS catalog_id, d."Id" AS form_id
                FROM tenant."FormDefinitions" AS d
                CROSS JOIN LATERAL jsonb_array_elements(
                    CASE WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                        THEN d."Draft" -> 'questions' ELSE '[]'::jsonb END
                ) AS q
                WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted" AND lower(btrim(q ->> 'catalogId')) = ANY({wanted}::text[])
                UNION
                SELECT lower(btrim(q ->> 'catalogId')) AS catalog_id, d."Id" AS form_id
                FROM tenant."FormDefinitions" AS d
                INNER JOIN tenant."FormDefinitionStates" AS s
                    ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id"
                INNER JOIN tenant."FormVersions" AS v
                    ON v."TenantId" = s."TenantId" AND v."Id" = s."ActiveVersionId"
                CROSS JOIN LATERAL jsonb_array_elements(
                    CASE WHEN jsonb_typeof(v."Questions") = 'array'
                        THEN v."Questions" ELSE '[]'::jsonb END
                ) AS q
                WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted" AND lower(btrim(q ->> 'catalogId')) = ANY({wanted}::text[])
            ) AS used
            GROUP BY used.catalog_id
            """).ToListAsync(ct);

        return rows.ToDictionary(row => row.CatalogId, row => row.Count);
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
        HashSet<Guid>? targetFields = fieldIds is null ? null : [.. fieldIds];
        var tenantId = tenantContext.RequiredTenantId;
        var usedFormIds = FormsUsingCatalog(tenantId, catalogId);
        var formsQuery = from form in context.Set<FormDefinition>().AsNoTracking()
                         where form.TenantId == tenantId && usedFormIds.Contains(form.Id)
                         join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                             on form.Id equals state.DefinitionId into stateGroup
                         from state in stateGroup.DefaultIfEmpty()
                         join version in context.Set<FormVersion>().AsNoTracking().Where(row => row.TenantId == tenantId)
                             on state.ActiveVersionId equals version.Id into versionGroup
                         from version in versionGroup.DefaultIfEmpty()
                         orderby form.Name, form.Id
                         select new
                         {
                             form.Id,
                             form.Name,
                             form.Draft,
                             ActiveQuestionsJson = version != null ? version.QuestionsJson : null,
                         };

        // Los filtros por destinatario van primero (E16): de ellos sale el motivo de un campo que no cambia de papel, tipo o fuente.
        var usages = new List<FormCatalogFieldUsageRow>(await FilterUsagesAsync(tenantId, catalogId, targetFields, maxPerField, ct));
        var seen = new HashSet<(Guid CatalogFieldId, Guid FormId, Guid QuestionFieldId)>();
        var counts = new Dictionary<Guid, int>();
        await foreach (var form in formsQuery.AsAsyncEnumerable().WithCancellation(ct))
        {
            AppendFieldUsages(catalogId, form.Id, form.Name, FormDraft.FromJson(form.Draft).Questions,
                FormCatalogFieldUsageVersion.Draft, targetFields, maxPerField, counts, seen, usages);
            if (form.ActiveQuestionsJson is not null)
            {
                AppendFieldUsages(catalogId, form.Id, form.Name, FormDraft.QuestionsFromJson(form.ActiveQuestionsJson),
                    FormCatalogFieldUsageVersion.Active, targetFields, maxPerField, counts, seen, usages);
            }

            if (targetFields is not null && targetFields.All(id => counts.GetValueOrDefault(id) >= maxPerField))
            {
                break;
            }
        }

        return usages;
    }

    // Cada pregunta del catálogo, en el borrador o en la versión activa, con un filtro por destinatario de uno de sus campos
    // (recipientFilters[].fieldId, como lo escribe FormRecipientFilter, E16), hasta maxPerField por campo en el orden del formulario.
    private async Task<IReadOnlyList<FormCatalogFieldUsageRow>> FilterUsagesAsync(Guid tenantId, Guid catalogId,
        HashSet<Guid>? targetFields, int maxPerField, CancellationToken ct)
    {
        var catalogText = catalogId.ToString("D");
        var everyField = targetFields is null;
        string[] wanted = [.. (targetFields ?? []).Select(id => id.ToString("D"))];
        var rows = await context.Database.SqlQuery<FilterUsageProjection>($"""
            SELECT ranked.catalog_field_id::uuid AS "CatalogFieldId", ranked.form_id AS "FormId", ranked.form_name AS "FormName",
                   ranked.field_id AS "FieldId", ranked.label AS "QuestionLabel", ranked.version AS "Version"
            FROM (
                SELECT used.catalog_field_id, used.form_id, d."Name" AS form_name, used.field_id, used.label, used.version,
                       row_number() OVER (PARTITION BY used.catalog_field_id
                           ORDER BY d."Name", d."Id", used.version, used.field_id) AS n
                FROM (
                    SELECT lower(btrim(f ->> 'fieldId')) AS catalog_field_id, d."Id" AS form_id, (q ->> 'fieldId')::uuid AS field_id,
                           coalesce(q ->> 'label', '') AS label, 0 AS version
                    FROM tenant."FormDefinitions" AS d
                    CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                        THEN d."Draft" -> 'questions' ELSE '[]'::jsonb END) AS q
                    CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(q -> 'recipientFilters') = 'array'
                        THEN q -> 'recipientFilters' ELSE '[]'::jsonb END) AS f
                    WHERE d."TenantId" = {tenantId} AND lower(btrim(q ->> 'catalogId')) = {catalogText}
                      AND ({everyField} OR lower(btrim(f ->> 'fieldId')) = ANY({wanted}::text[]))
                    UNION
                    SELECT lower(btrim(f ->> 'fieldId')), d."Id", (q ->> 'fieldId')::uuid, coalesce(q ->> 'label', ''), 1
                    FROM tenant."FormDefinitions" AS d
                    INNER JOIN tenant."FormDefinitionStates" AS s ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id"
                    INNER JOIN tenant."FormVersions" AS v ON v."TenantId" = s."TenantId" AND v."Id" = s."ActiveVersionId"
                    CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(v."Questions") = 'array'
                        THEN v."Questions" ELSE '[]'::jsonb END) AS q
                    CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(q -> 'recipientFilters') = 'array'
                        THEN q -> 'recipientFilters' ELSE '[]'::jsonb END) AS f
                    WHERE d."TenantId" = {tenantId} AND lower(btrim(q ->> 'catalogId')) = {catalogText}
                      AND ({everyField} OR lower(btrim(f ->> 'fieldId')) = ANY({wanted}::text[]))
                ) AS used
                INNER JOIN tenant."FormDefinitions" AS d ON d."TenantId" = {tenantId} AND d."Id" = used.form_id AND NOT d."IsDeleted"
            ) AS ranked
            WHERE ranked.n <= {maxPerField}
            ORDER BY ranked.catalog_field_id, ranked.n
            """).ToListAsync(ct);
        return [.. rows.Select(row => new FormCatalogFieldUsageRow(row.CatalogFieldId, new FormCatalogFieldUsage(row.FormId, row.FormName,
            row.FieldId, row.QuestionLabel, (FormCatalogFieldUsageVersion)row.Version), ByFilter: true))];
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
        string[] wanted = [.. itemIds.Distinct().Select(id => id.ToString("D"))];
        return await context.Database.SqlQuery<Guid>($"""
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
    }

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
                    version.ContentHash))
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
                    version.ContentHash)).SingleOrDefaultAsync(ct);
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
        Guid formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(audiences);
        if (audiences.Count == 0 || formId == Guid.Empty || versionId == Guid.Empty)
        {
            return Task.FromResult<FormStoredPublishedVersionRow?>(null);
        }

        FormAudience[] allowed = [.. audiences.Distinct()];
        return FormAvailabilityQueryFilters.Available(context, tenantContext.RequiredTenantId)
            .Where(row => row.Form.Id == formId && row.Version.Id == versionId && allowed.Contains(row.Version.Audience))
            .Select(AvailableVersionRow)
            .SingleOrDefaultAsync(ct);
    }

    private IQueryable<Guid> FormsUsingCatalog(Guid tenantId, Guid catalogId)
    {
        var catalogText = catalogId.ToString("D");
        return context.Database.SqlQuery<Guid>($"""
            SELECT d."Id" AS "Value"
            FROM tenant."FormDefinitions" AS d
            WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted"
              AND EXISTS (
                  SELECT 1
                  FROM jsonb_array_elements(
                      CASE WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                          THEN d."Draft" -> 'questions' ELSE '[]'::jsonb END
                  ) AS q
                  WHERE lower(btrim(q ->> 'catalogId')) = {catalogText}
              )
            UNION
            SELECT d."Id" AS "Value"
            FROM tenant."FormDefinitions" AS d
            INNER JOIN tenant."FormDefinitionStates" AS s
                ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id"
            INNER JOIN tenant."FormVersions" AS v
                ON v."TenantId" = s."TenantId" AND v."Id" = s."ActiveVersionId"
            WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted"
              AND EXISTS (
                  SELECT 1
                  FROM jsonb_array_elements(
                      CASE WHEN jsonb_typeof(v."Questions") = 'array'
                          THEN v."Questions" ELSE '[]'::jsonb END
                  ) AS q
                  WHERE lower(btrim(q ->> 'catalogId')) = {catalogText}
              )
            """);
    }

    private static void AppendFieldUsages(Guid catalogId, Guid formId, string formName,
        IReadOnlyList<FormDraftQuestion> questions, FormCatalogFieldUsageVersion version,
        HashSet<Guid>? targetFields, int maxPerField, Dictionary<Guid, int> counts,
        HashSet<(Guid CatalogFieldId, Guid FormId, Guid QuestionFieldId)> seen, List<FormCatalogFieldUsageRow> usages)
    {
        foreach (var question in questions)
        {
            if (question.CatalogId != catalogId || question.Presentation is not { } presentation) continue;
            var fieldIds = presentation.Title.Concat(presentation.Description)
                .Select(FormCatalogPresentation.FieldIdOf)
                .OfType<Guid>()
                .Distinct();
            foreach (var catalogFieldId in fieldIds)
            {
                if (targetFields is not null && !targetFields.Contains(catalogFieldId)) continue;
                var currentCount = counts.GetValueOrDefault(catalogFieldId);
                if (currentCount >= maxPerField) continue;
                if (seen.Add((catalogFieldId, formId, question.FieldId)))
                {
                    counts[catalogFieldId] = currentCount + 1;
                    usages.Add(new FormCatalogFieldUsageRow(catalogFieldId,
                        new FormCatalogFieldUsage(formId, formName, question.FieldId, question.Label, version)));
                }
            }
        }
    }

    // Los filtros de la lista y de overview, en una sola función (E15, B10, precisión 3): los formularios de la organización activa,
    // con la búsqueda sobre el nombre que muestra cada ruta, el estado pedido y, en la misma consulta paginada, la última respuesta (la
    // de Number = LastRecordNumber, por el índice único de FormRecords). La lista busca por el nombre del borrador; overview, por el de
    // la versión activa, y trae solo los publicados: con su búsqueda, la versión activa queda solo si su nombre coincide. Ese nombre
    // no tiene índice trigram: una organización tiene pocos formularios, como dice la precisión 3 de sus órdenes.
    private IQueryable<FormSortRow> ListRows(Guid tenantId, string? search, FormStatusFilter? status, bool overview)
    {
        var definitions = context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId);
        var versions = context.Set<FormVersion>().AsNoTracking().Where(version => version.TenantId == tenantId);
        if (overview) versions = versions.ApplySearch(search, version => version.Name);
        else definitions = definitions.ApplySearch(search, form => form.Name);

        var rows = from form in definitions
                   join state in context.Set<FormDefinitionState>().AsNoTracking().Where(row => row.TenantId == tenantId)
                       on form.Id equals state.DefinitionId into stateGroup
                   from state in stateGroup.DefaultIfEmpty()
                   join version in versions on state.ActiveVersionId equals version.Id into versionGroup
                   from version in versionGroup.DefaultIfEmpty()
                   join last in context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId)
                       on new { DefinitionId = form.Id, Number = state.LastRecordNumber } equals new { last.DefinitionId, last.Number }
                       into lastGroup
                   from last in lastGroup.DefaultIfEmpty()
                   join counts in QuestionCounts(tenantId) on form.Id equals counts.Id
                   select new FormSortRow
                   {
                       Id = form.Id,
                       Name = form.Name,
                       ActiveName = version != null ? version.Name : null,
                       Prefix = form.Prefix,
                       Audience = form.Audience,
                       Status = state != null && state.ActiveVersionId != null ? FormStatus.Published : FormStatus.Draft,
                       StatusRank = state != null && state.DeactivatedAtUtc != null ? 2
                           : state != null && state.ActiveVersionId != null ? 0 : 1,
                       DeactivatedAtUtc = state != null ? state.DeactivatedAtUtc : null,
                       QuestionCount = counts.QuestionCount,
                       UpdatedAtUtc = form.ModifiedAtUtc ?? form.CreatedAtUtc,
                       ActiveVersionId = state != null ? state.ActiveVersionId : null,
                       LastRecordNumber = state != null && state.LastRecordNumber > 0 ? (int?)state.LastRecordNumber : null,
                       LastRecordId = last != null ? (Guid?)last.Id : null,
                       LastRecordAtUtc = last != null ? (DateTime?)last.SubmittedAtUtc : null,
                   };

        // «Todos» son los activos: publicados y borradores; los dados de baja tienen su propio filtro (E17).
        if (overview) rows = rows.Where(row => row.ActiveName != null);
        return status switch
        {
            FormStatusFilter.Published => rows.Where(row => row.DeactivatedAtUtc == null && row.ActiveVersionId != null),
            FormStatusFilter.Drafts => rows.Where(row => row.DeactivatedAtUtc == null && row.ActiveVersionId == null),
            FormStatusFilter.Deactivated => rows.Where(row => row.DeactivatedAtUtc != null),
            _ => rows.Where(row => row.DeactivatedAtUtc == null),
        };
    }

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
                              PublishedAtUtc = publication != null && publication.CompletedAtUtc != null
                                  ? publication.CompletedAtUtc.Value
                                  : version.CreatedAtUtc,
                          }).ToListAsync(ct);

        return rows.ToDictionary(row => row.Id, row => new FormStoredActiveVersionRow(row.Id, row.Number, AsUtc(row.PublishedAtUtc)));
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
             state != null ? state.LastRecordNumber : 0)).SingleOrDefaultAsync(ct);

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
                val.ChoiceValue))
            .ToListAsync(ct);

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
                valuesByRecord.GetValueOrDefault(h.Id) ?? [])),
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
        Guid? DeactivatedByUserId, bool HasRecords, int LastRecordNumber);

    private sealed class FormSortRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? ActiveName { get; init; }
        public string Prefix { get; init; } = string.Empty;
        public FormAudience Audience { get; init; }
        public FormStatus Status { get; init; }
        public int StatusRank { get; init; }
        public DateTime? DeactivatedAtUtc { get; init; }
        public int QuestionCount { get; init; }
        public DateTime UpdatedAtUtc { get; init; }
        public Guid? ActiveVersionId { get; init; }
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

    private sealed class CatalogUsageCountProjection
    {
        public Guid CatalogId { get; init; }
        public int Count { get; init; }
    }

    private sealed class FilterUsageProjection
    {
        public Guid CatalogFieldId { get; init; }
        public Guid FormId { get; init; }
        public string FormName { get; init; } = string.Empty;
        public Guid FieldId { get; init; }
        public string QuestionLabel { get; init; } = string.Empty;
        public int Version { get; init; }
    }
}
