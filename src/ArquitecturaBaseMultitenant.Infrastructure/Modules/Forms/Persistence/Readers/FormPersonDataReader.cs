using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// Proyecta los datos de las personas de la organización activa (E16). El uso de un dato sale de los filtros según quien lo recibe
/// (<c>recipientFilters[].personDataId</c>) de las preguntas del borrador y de la versión activa de cada formulario, en jsonb y en
/// una sola consulta por página; cuántas personas tienen un dato, de las claves del jsonb de sus valores.
/// </summary>
internal sealed class FormPersonDataReader(ApplicationDbContext context, ITenantContext tenantContext) : IFormPersonDataReader
{
    // El tipo ordena por su texto guardado; el estado, primero los activos (264). Sin orden pedido, en su posición.
    private static readonly SortMap<DataProjection> Sort = new()
    {
        ["position"] = data => data.Position,
        ["name"] = data => data.Name,
        ["key"] = data => data.Key,
        ["type"] = data => data.Type,
        ["catalogName"] = data => data.CatalogName,
        ["status"] = data => data.IsActive ? 0 : 1,
    };

    private static readonly SortDescriptor DefaultSort = new("position", Descending: false);

    public async Task<PagedResult<FormPersonDataRow>> ListAsync(ListFormPersonDataRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        var definitions = context.Set<FormPersonDataDefinition>().AsNoTracking()
            .Where(data => data.TenantId == tenantId)
            .ApplySearch(request.Search, data => data.Name, data => data.Key);
        definitions = request.Status switch
        {
            FormPersonDataStatusFilter.Active => definitions.Where(data => data.IsActive),
            FormPersonDataStatusFilter.Inactive => definitions.Where(data => !data.IsActive),
            _ => definitions,
        };
        var page = await Project(tenantId, definitions)
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, data => data.Id)
            .ToPagedResultAsync(request, ct);
        var rows = await RowsAsync(tenantId, page.Items, ct);
        return page.Map(data => rows[data.Id]);
    }

    public async Task<FormPersonDataRow?> FindAsync(Guid personDataId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var found = await Project(tenantId, context.Set<FormPersonDataDefinition>().AsNoTracking()
                .Where(data => data.TenantId == tenantId && data.Id == personDataId))
            .SingleOrDefaultAsync(ct);
        return found is null ? null : (await RowsAsync(tenantId, [found], ct))[found.Id];
    }

    public async Task<IReadOnlyList<FormCatalogFieldUsage>> ListUsagesAsync(Guid personDataId, int max, CancellationToken ct)
    {
        if (max <= 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var usages = await Usages(tenantId, [personDataId.ToString("D")])
            .OrderBy(usage => usage.FormName).ThenBy(usage => usage.FormId).ThenBy(usage => usage.Version)
            .ThenBy(usage => usage.QuestionLabel).ThenBy(usage => usage.FieldId)
            .Take(max)
            .ToListAsync(ct);
        return [.. usages.Select(usage => new FormCatalogFieldUsage(usage.FormId, usage.FormName, usage.FieldId, usage.QuestionLabel,
            (FormCatalogFieldUsageVersion)usage.Version))];
    }

    public async Task<int> CountValuesAsync(Guid personDataId, CancellationToken ct) =>
        (await ValueCountsAsync(tenantContext.RequiredTenantId, [personDataId.ToString("D")], ct)).GetValueOrDefault(personDataId);

    public Task<PagedResult<FormPersonDataCatalogRow>> ListCatalogsAsync(ListFormPersonDataLookupsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && catalog.Source == FormCatalogSource.Manual && catalog.IsActive)
            .ApplySearch(request.Search, catalog => catalog.Name)
            .OrderBy(catalog => catalog.Name).ThenBy(catalog => catalog.Id)
            .Select(catalog => new FormPersonDataCatalogRow(catalog.Id, catalog.Name, context.Set<FormCatalogItem>()
                .Count(item => item.TenantId == tenantId && item.CatalogId == catalog.Id && item.IsActive)))
            .ToPagedResultAsync(request, ct);
    }

    private IQueryable<DataProjection> Project(Guid tenantId, IQueryable<FormPersonDataDefinition> definitions) =>
        from data in definitions
        join catalog in context.Set<FormCatalog>().AsNoTracking().Where(catalog => catalog.TenantId == tenantId)
            on data.CatalogId equals (Guid?)catalog.Id into catalogs
        from catalog in catalogs.DefaultIfEmpty()
        select new DataProjection
        {
            Id = data.Id,
            Key = data.Key,
            Name = data.Name,
            Type = data.Type,
            CatalogId = data.CatalogId,
            CatalogName = catalog != null ? catalog.Name : null,
            IsActive = data.IsActive,
            Position = data.Position,
            Version = data.Version,
        };

    // «Lo usan» y cuántas personas tienen cada dato de la página, en una consulta cada uno: los formularios distintos, por nombre.
    private async Task<IReadOnlyDictionary<Guid, FormPersonDataRow>> RowsAsync(Guid tenantId, IReadOnlyList<DataProjection> page,
        CancellationToken ct)
    {
        string[] wanted = [.. page.Select(data => data.Id.ToString("D"))];
        var forms = wanted.Length == 0
            ? []
            : await Usages(tenantId, wanted)
                .Select(usage => new { usage.PersonDataId, usage.FormId, usage.FormName })
                .Distinct()
                .ToListAsync(ct);
        var usedBy = forms.GroupBy(usage => usage.PersonDataId).ToDictionary(group => group.Key, group => group
            .OrderBy(usage => usage.FormName, StringComparer.Ordinal).ThenBy(usage => usage.FormId)
            .Select(usage => usage.FormName)
            .ToArray());
        var counts = await ValueCountsAsync(tenantId, wanted, ct);
        return page.ToDictionary(data => data.Id, data =>
        {
            var names = usedBy.GetValueOrDefault(data.Id) ?? [];
            return new FormPersonDataRow(data.Id, data.Key, data.Name, data.Type, data.CatalogId, data.CatalogName, data.IsActive,
                [.. names.Take(FormPersonDataLimits.MaxUsedByNames)], names.Length, counts.GetValueOrDefault(data.Id), data.Version);
        });
    }

    // Cada filtro de cada pregunta del borrador y de la versión activa que usa uno de los datos pedidos (por su texto "D"), con el
    // formulario y la pregunta: Version 0 es el borrador y 1 la versión activa, como FormCatalogFieldUsageVersion.
    private IQueryable<UsageProjection> Usages(Guid tenantId, string[] wanted) => context.Database.SqlQuery<UsageProjection>($"""
        SELECT used.data_id::uuid AS "PersonDataId", used.form_id AS "FormId", d."Name" AS "FormName", used.field_id AS "FieldId",
               used.label AS "QuestionLabel", used.version AS "Version"
        FROM (
            SELECT lower(btrim(f ->> 'personDataId')) AS data_id, d."Id" AS form_id, (q ->> 'fieldId')::uuid AS field_id,
                   coalesce(q ->> 'label', '') AS label, 0 AS version
            FROM tenant."FormDefinitions" AS d
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                THEN d."Draft" -> 'questions' ELSE '[]'::jsonb END) AS q
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(q -> 'recipientFilters') = 'array'
                THEN q -> 'recipientFilters' ELSE '[]'::jsonb END) AS f
            WHERE d."TenantId" = {tenantId} AND lower(btrim(f ->> 'personDataId')) = ANY({wanted}::text[])
            UNION
            SELECT lower(btrim(f ->> 'personDataId')) AS data_id, d."Id" AS form_id, (q ->> 'fieldId')::uuid AS field_id,
                   coalesce(q ->> 'label', '') AS label, 1 AS version
            FROM tenant."FormDefinitions" AS d
            INNER JOIN tenant."FormDefinitionStates" AS s ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id"
            INNER JOIN tenant."FormVersions" AS v ON v."TenantId" = s."TenantId" AND v."Id" = s."ActiveVersionId"
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(v."Questions") = 'array'
                THEN v."Questions" ELSE '[]'::jsonb END) AS q
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(q -> 'recipientFilters') = 'array'
                THEN q -> 'recipientFilters' ELSE '[]'::jsonb END) AS f
            WHERE d."TenantId" = {tenantId} AND lower(btrim(f ->> 'personDataId')) = ANY({wanted}::text[])
        ) AS used
        INNER JOIN tenant."FormDefinitions" AS d ON d."TenantId" = {tenantId} AND d."Id" = used.form_id
        """);

    // Una fila por persona: la clave del jsonb es la identidad del dato como la escribe FormPersonDataValues (Guid "D").
    private async Task<IReadOnlyDictionary<Guid, int>> ValueCountsAsync(Guid tenantId, string[] wanted, CancellationToken ct)
    {
        if (wanted.Length == 0) return new Dictionary<Guid, int>();
        var rows = await context.Database.SqlQuery<ValueCountProjection>($"""
            SELECT k.key::uuid AS "PersonDataId", count(*)::int AS "Count"
            FROM tenant."FormPersonDataValues" AS v
            CROSS JOIN LATERAL jsonb_object_keys(v."Values") AS k(key)
            WHERE v."TenantId" = {tenantId} AND k.key = ANY({wanted}::text[])
            GROUP BY k.key
            """).ToListAsync(ct);
        return rows.ToDictionary(row => row.PersonDataId, row => row.Count);
    }

    private sealed class DataProjection
    {
        public Guid Id { get; init; }
        public string Key { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public FormPersonDataType Type { get; init; }
        public Guid? CatalogId { get; init; }
        public string? CatalogName { get; init; }
        public bool IsActive { get; init; }
        public int Position { get; init; }
        public uint Version { get; init; }
    }

    private sealed class UsageProjection
    {
        public Guid PersonDataId { get; init; }
        public Guid FormId { get; init; }
        public string FormName { get; init; } = string.Empty;
        public Guid FieldId { get; init; }
        public string QuestionLabel { get; init; } = string.Empty;
        public int Version { get; init; }
    }

    private sealed class ValueCountProjection
    {
        public Guid PersonDataId { get; init; }
        public int Count { get; init; }
    }
}
