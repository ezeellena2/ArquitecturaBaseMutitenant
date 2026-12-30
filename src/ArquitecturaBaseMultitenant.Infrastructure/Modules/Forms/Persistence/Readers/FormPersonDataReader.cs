using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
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

    // La tabla de valores: la persona por su nombre (sin cuenta, al final) y un dato por su texto, con lo vacío al final (264).
    private static readonly SortMap<PersonProjection> PeopleSort = new()
    {
        ["name"] = person => person.Name,
        ["attribute"] = person => person.SortText,
    };

    private static readonly SortDescriptor DefaultPeopleSort = new("name", Descending: false);

    // Sin filtros fijos, toda opción contiene el objeto vacío. El valor de un dato de catálogo es la identidad de su opción.
    private const string EmptyMatch = "{}";
    private const string UuidPattern = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$";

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

    public async Task<IReadOnlyList<FormPersonDataUsageRow>> ListUsagesAsync(Guid personDataId, int max, CancellationToken ct)
    {
        if (max <= 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var usages = await Usages(tenantId, [personDataId.ToString("D")])
            .OrderBy(usage => usage.FormName).ThenBy(usage => usage.FormId).ThenBy(usage => usage.Version)
            .ThenBy(usage => usage.QuestionLabel).ThenBy(usage => usage.FieldId)
            .Take(max)
            .ToListAsync(ct);
        return [.. usages.Select(usage => new FormPersonDataUsageRow(personDataId, new FormCatalogFieldUsage(usage.FormId, usage.FormName,
            usage.FieldId, usage.QuestionLabel, (FormCatalogFieldUsageVersion)usage.Version)))];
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

    public Task<PagedResult<FormPersonDataOptionRow>> ListOptionsAsync(ListFormPersonDataLookupsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormPersonDataDefinition>().AsNoTracking()
            .Where(data => data.TenantId == tenantId && data.IsActive && data.Type == FormPersonDataType.Catalog)
            .ApplySearch(request.Search, data => data.Name)
            .OrderBy(data => data.Position).ThenBy(data => data.Id)
            .Select(data => new FormPersonDataOptionRow(data.Id, data.Name, data.CatalogId))
            .ToPagedResultAsync(request, ct);
    }

    public async Task<IReadOnlyList<FormPersonDataActiveRow>> ListActiveAsync(CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<FormPersonDataDefinition>().AsNoTracking()
            .Where(data => data.TenantId == tenantId && data.IsActive)
            .OrderBy(data => data.Position).ThenBy(data => data.Id)
            .Select(data => new FormPersonDataActiveRow(data.Id, data.Name, data.Type, data.CatalogId, data.Key) { Version = data.Version })
            .ToListAsync(ct);
    }

    public async Task<PagedResult<FormPersonDataValuesRow>> ListValuesAsync(ListFormPersonDataValuesRequest request,
        IReadOnlyList<FormPersonDataActiveRow> active, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(active);
        var tenantId = tenantContext.RequiredTenantId;
        var members = OrganizationUserReader.ListedMembers(context, tenantId);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            // Solo por el nombre: la tabla no muestra correos y no se busca por ellos.
            var named = MemberSearch.MatchingMemberIdsByName(context, tenantId, request.Search);
            members = members.Where(member => named.Contains(member.Id));
        }

        var states = OrganizationUserReader.StatesOf(context, members, tenantId, nowUtc);
        if (request.Status is { } status) states = states.Where(row => row.State == status);
        var sort = SortDescriptor.Parse(request.Sort);
        var sortData = string.Equals(sort?.Field, "attribute", StringComparison.OrdinalIgnoreCase)
            ? active.FirstOrDefault(data => data.Id == request.SortAttributeId)
            : null;
        var people = sortData is null
            ? states.Select(row => new PersonProjection { MemberId = row.MemberId, Name = row.DisplayName, State = row.State })
            : from row in states
              join text in SortTexts(tenantId, sortData) on row.MemberId equals text.MemberId into texts
              from text in texts.DefaultIfEmpty()
              select new PersonProjection
              {
                  MemberId = row.MemberId,
                  Name = row.DisplayName,
                  State = row.State,
                  SortText = text == null ? null : text.Text,
              };
        var page = await people.ApplySort(sort, PeopleSort, DefaultPeopleSort, person => person.MemberId).ToPagedResultAsync(request, ct);
        if (page.Items.Count == 0) return page.WithItems<FormPersonDataValuesRow>([]);

        var memberIds = page.Items.Select(person => person.MemberId).ToArray();
        var roles = (await context.RoleAssignments.AsNoTracking()
                .Where(assignment => assignment.TenantId == tenantId && assignment.CompanyId == null && memberIds.Contains(assignment.MemberId))
                .Join(context.Roles.AsNoTracking(), assignment => new { assignment.TenantId, assignment.RoleId },
                    role => new { role.TenantId, RoleId = role.Id }, (assignment, role) => new { assignment.MemberId, role.Name })
                .OrderBy(row => row.Name)
                .ToListAsync(ct))
            .GroupBy(row => row.MemberId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Name).ToArray());
        var rows = await context.Set<FormPersonDataValues>().AsNoTracking()
            .Where(values => values.TenantId == tenantId && memberIds.Contains(values.MemberId))
            .ToDictionaryAsync(values => values.MemberId, ct);
        var stored = rows.ToDictionary(pair => pair.Key, pair => pair.Value.ReadValues());
        var labels = await OptionLabelsAsync(tenantId, active, stored.Values, ct);
        return page.Map(person => new FormPersonDataValuesRow(person.MemberId, person.Name ?? string.Empty,
            roles.GetValueOrDefault(person.MemberId) ?? [], person.State,
            ValuesOf(stored.GetValueOrDefault(person.MemberId), active, labels), rows.GetValueOrDefault(person.MemberId)?.Version));
    }

    public async Task<FormMemberPersonDataResponse?> FindMemberAsync(Guid memberId, IReadOnlyList<FormPersonDataActiveRow> active,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(active);
        if (!await IsMemberAsync(memberId, ct)) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var row = await context.Set<FormPersonDataValues>().AsNoTracking()
            .SingleOrDefaultAsync(values => values.TenantId == tenantId && values.MemberId == memberId, ct);
        var stored = row?.ReadValues();
        var labels = await OptionLabelsAsync(tenantId, active, stored is null ? [] : [stored], ct);
        return new FormMemberPersonDataResponse([.. active.Select(data => new FormPersonDataDefinitionItem(data.Id, data.Name, data.Type))],
            ValuesOf(stored, active, labels), row?.Version);
    }

    public Task<bool> IsMemberAsync(Guid memberId, CancellationToken ct) =>
        OrganizationUserReader.ListedMembers(context, tenantContext.RequiredTenantId).AnyAsync(member => member.Id == memberId, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> ListRecipientValuesAsync(Guid userId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var row = await context.Set<FormPersonDataValues>().AsNoTracking()
            .Where(values => values.TenantId == tenantId && context.Members.Any(member => member.TenantId == tenantId
                && member.Id == values.MemberId && member.UserId == userId && member.Status == MemberStatus.Active))
            .SingleOrDefaultAsync(ct);
        return row?.ReadValues() ?? new Dictionary<Guid, string>();
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListMemberValuesAsync(Guid memberId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var row = await context.Set<FormPersonDataValues>().AsNoTracking()
            .SingleOrDefaultAsync(values => values.TenantId == tenantId && values.MemberId == memberId, ct);
        return row?.ReadValues() ?? new Dictionary<Guid, string>();
    }

    public async Task<IReadOnlyList<Guid>> ListMembersWithValuesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(memberIds);
        if (memberIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<FormPersonDataValues>().AsNoTracking()
            .Where(values => values.TenantId == tenantId && memberIds.Contains(values.MemberId)
                && values.Values != FormPersonDataValues.EmptyValues)
            .Select(values => values.MemberId)
            .ToListAsync(ct);
    }

    // Todo en una consulta y sin traer opciones: las personas activas con formrecords.create por un rol de la organización (como
    // RoleReader), la opción que cada una tiene en cada dato si es de la fuente del dato (activa o dada de baja, como al mandar), las
    // combinaciones completas sin repetir, y las opciones agrupadas por los valores de esos campos con los filtros fijos. La más
    // grande gana; el empate, por sus identidades, para que dé siempre la misma.
    public async Task<FormOfferOptionCounts> CountOfferOptionsAsync(FormOfferOptionCountQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var tenantId = tenantContext.RequiredTenantId;
        var match = string.IsNullOrWhiteSpace(query.Match) ? EmptyMatch : query.Match;
        if (query.RecipientFields.Count == 0)
        {
            var total = await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value"
                FROM tenant."FormCatalogItems" AS item
                WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {query.CatalogId} AND item."IsActive"
                    AND item."FieldValuesJson" @> {match}::jsonb
                """).SingleAsync(ct);
            return new FormOfferOptionCounts(total, null, new Dictionary<Guid, int>());
        }

        string[] keys = [.. query.RecipientFields.Select(field => field.FieldKey)];
        string[] dataIds = [.. query.RecipientFields.Select(field => field.PersonDataId.ToString("D"))];
        Guid[] sources = [.. query.RecipientFields.Select(field => field.SourceCatalogId)];
        var rows = await context.Database.SqlQuery<OfferCountProjection>($"""
            WITH filters AS (
                SELECT f.key, f.data_id, f.source, f.ord::int AS ord
                FROM unnest({keys}::text[], {dataIds}::text[], {sources}::uuid[]) WITH ORDINALITY AS f(key, data_id, source, ord)
            ),
            people AS (
                SELECT m."Id" AS member_id, coalesce(v."Values", jsonb_build_object()) AS vals
                FROM tenant."Members" AS m
                LEFT JOIN tenant."FormPersonDataValues" AS v ON v."TenantId" = m."TenantId" AND v."MemberId" = m."Id"
                WHERE m."TenantId" = {tenantId} AND m."Status" = {nameof(MemberStatus.Active)} AND m."UserId" IS NOT NULL
                    AND EXISTS (
                        SELECT 1
                        FROM tenant."RoleAssignments" AS a
                        INNER JOIN tenant."Roles" AS r ON r."TenantId" = a."TenantId" AND r."Id" = a."RoleId"
                        WHERE a."TenantId" = m."TenantId" AND a."MemberId" = m."Id" AND a."CompanyId" IS NULL
                            AND r."Scope" = {nameof(RoleScope.Organization)} AND {Permissions.Forms.RecordsCreate} = ANY(r."Permissions"))
            ),
            held AS (
                SELECT p.member_id, f.ord, f.data_id, o."Id"::text AS value
                FROM people AS p
                CROSS JOIN filters AS f
                LEFT JOIN tenant."FormCatalogItems" AS o ON o."TenantId" = {tenantId} AND o."CatalogId" = f.source
                    AND o."Id" = CASE WHEN (p.vals ->> f.data_id) ~* {UuidPattern} THEN (p.vals ->> f.data_id)::uuid END
            ),
            combos AS (
                SELECT DISTINCT complete.combo
                FROM (
                    SELECT array_agg(h.value ORDER BY h.ord) AS combo
                    FROM held AS h
                    GROUP BY h.member_id
                    HAVING count(h.value) = {keys.Length}
                ) AS complete
            ),
            offered AS (
                SELECT keyed.combo, count(*)::int AS options
                FROM (
                    SELECT ARRAY(SELECT item."FieldValuesJson" ->> f.key FROM filters AS f ORDER BY f.ord) AS combo
                    FROM tenant."FormCatalogItems" AS item
                    WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {query.CatalogId} AND item."IsActive"
                        AND item."FieldValuesJson" @> {match}::jsonb
                ) AS keyed
                GROUP BY keyed.combo
            ),
            best AS (
                SELECT c.combo, coalesce(o.options, 0) AS options
                FROM combos AS c
                LEFT JOIN offered AS o ON o.combo = c.combo
                ORDER BY options DESC, c.combo
                LIMIT 1
            )
            SELECT 0 AS "Kind", NULL::uuid AS "PersonDataId", b.options AS "Count",
                (SELECT string_agg(o."Text", ', ' ORDER BY f.ord)
                 FROM filters AS f
                 INNER JOIN tenant."FormCatalogItems" AS o ON o."TenantId" = {tenantId} AND o."CatalogId" = f.source
                     AND o."Id" = b.combo[f.ord]::uuid) AS "Label"
            FROM best AS b
            UNION ALL
            SELECT 1, h.data_id::uuid, (count(DISTINCT h.member_id) FILTER (WHERE h.value IS NULL))::int, NULL::text
            FROM held AS h
            GROUP BY h.data_id
            """).ToListAsync(ct);
        var best = rows.FirstOrDefault(row => row.Kind == 0);
        return new FormOfferOptionCounts(best?.Count ?? 0, best?.Label,
            rows.Where(row => row.Kind == 1 && row.PersonDataId is not null).ToDictionary(row => row.PersonDataId!.Value, row => row.Count));
    }

    // Una sola pasada por las filas de la organización, la misma con una opción o con quinientas: el valor de cada dato de ese
    // catálogo (la clave es la identidad del dato y el valor, la de la opción, las dos como las escribe FormPersonDataValues, Guid "D")
    // se cruza por igualdad con las opciones pedidas, que PostgreSQL resuelve con un hash y no revisando las filas por cada una.
    public async Task<IReadOnlyList<Guid>> ListCatalogItemsHeldAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        string[] wanted = [.. itemIds.Distinct().Select(itemId => itemId.ToString("D"))];
        var held = await context.Database.SqlQuery<string>($"""
            SELECT DISTINCT probe.item_id AS "Value"
            FROM tenant."FormPersonDataDefinitions" AS d
            INNER JOIN tenant."FormPersonDataValues" AS v ON v."TenantId" = d."TenantId"
            INNER JOIN unnest({wanted}) AS probe(item_id) ON probe.item_id = v."Values" ->> d."Id"::text
            WHERE d."TenantId" = {tenantId} AND d."CatalogId" = {catalogId}
            """).ToListAsync(ct);
        return [.. held.Select(itemId => Guid.ParseExact(itemId, "D"))];
    }

    public Task<PagedResult<FormPersonDataChoiceRow>> ListChoicesAsync(Guid catalogId, ListFormPersonDataLookupsRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormCatalogItem>().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.CatalogId == catalogId && item.IsActive)
            .ApplySearch(request.Search, item => item.Text)
            .OrderBy(item => item.Position).ThenBy(item => item.Id)
            .Select(item => new FormPersonDataChoiceRow(item.Id, item.Text))
            .ToPagedResultAsync(request, ct);
    }

    // El texto que ordena la tabla por un dato, uno por persona que lo tiene: el valor de un texto o el texto de la opción de uno de
    // catálogo, también dada de baja; una opción que ya no es de su fuente no ordena, como no se muestra. La clave del jsonb es la
    // identidad del dato como la escribe FormPersonDataValues (Guid "D").
    private IQueryable<SortTextProjection> SortTexts(Guid tenantId, FormPersonDataActiveRow data)
    {
        var key = data.Id.ToString("D");
        return data.Type == FormPersonDataType.Catalog
            ? context.Database.SqlQuery<SortTextProjection>($"""
                SELECT v."MemberId" AS "MemberId", i."Text" AS "Text"
                FROM tenant."FormPersonDataValues" AS v
                INNER JOIN tenant."FormCatalogItems" AS i ON i."TenantId" = v."TenantId" AND i."CatalogId" = {data.CatalogId}
                    AND i."Id"::text = v."Values" ->> {key}
                WHERE v."TenantId" = {tenantId}
                """)
            : context.Database.SqlQuery<SortTextProjection>($"""
                SELECT v."MemberId" AS "MemberId", v."Values" ->> {key} AS "Text"
                FROM tenant."FormPersonDataValues" AS v
                WHERE v."TenantId" = {tenantId} AND (v."Values" ->> {key}) IS NOT NULL
                """);
    }

    // Los textos de las opciones que nombran los valores de catálogo de esas personas, activas y dadas de baja, en una consulta.
    private async Task<IReadOnlyDictionary<Guid, OptionLabel>> OptionLabelsAsync(Guid tenantId, IReadOnlyList<FormPersonDataActiveRow> active,
        IEnumerable<IReadOnlyDictionary<Guid, string>> stored, CancellationToken ct)
    {
        var catalogData = active.Where(data => data.Type == FormPersonDataType.Catalog && data.CatalogId is not null)
            .Select(data => data.Id).ToHashSet();
        Guid[] optionIds = [.. stored.SelectMany(values => values.Where(pair => catalogData.Contains(pair.Key)))
            .Select(pair => Guid.TryParse(pair.Value, out var optionId) ? optionId : Guid.Empty)
            .Where(optionId => optionId != Guid.Empty)
            .Distinct()];
        if (optionIds.Length == 0) return new Dictionary<Guid, OptionLabel>();
        Guid[] sources = [.. active.Where(data => catalogData.Contains(data.Id)).Select(data => data.CatalogId!.Value).Distinct()];
        return await context.Set<FormCatalogItem>().AsNoTracking()
            .Where(item => item.TenantId == tenantId && sources.Contains(item.CatalogId) && optionIds.Contains(item.Id))
            .Select(item => new OptionLabel(item.Id, item.CatalogId, item.Text, item.IsActive))
            .ToDictionaryAsync(item => item.Id, ct);
    }

    // Los valores de los datos activos, en su orden: un texto se muestra tal cual; uno de catálogo, con el texto de su opción, y
    // marcada si está dada de baja. Una opción que ya no es de la fuente del dato no se muestra.
    private static Dictionary<Guid, FormPersonDataValueResponse> ValuesOf(IReadOnlyDictionary<Guid, string>? stored,
        IReadOnlyList<FormPersonDataActiveRow> active, IReadOnlyDictionary<Guid, OptionLabel> labels)
    {
        var values = new Dictionary<Guid, FormPersonDataValueResponse>();
        if (stored is null) return values;
        foreach (var data in active)
        {
            if (!stored.TryGetValue(data.Id, out var value)) continue;
            if (data.Type == FormPersonDataType.Text)
                values[data.Id] = new FormPersonDataValueResponse(value, value, Inactive: false);
            else if (Guid.TryParse(value, out var optionId) && labels.TryGetValue(optionId, out var label) && label.CatalogId == data.CatalogId)
                values[data.Id] = new FormPersonDataValueResponse(value, label.Text, Inactive: !label.IsActive);
        }

        return values;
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
        INNER JOIN tenant."FormDefinitions" AS d ON d."TenantId" = {tenantId} AND d."Id" = used.form_id AND NOT d."IsDeleted"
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

    private sealed class PersonProjection
    {
        public Guid MemberId { get; init; }
        public string? Name { get; init; }
        public OrganizationUserState State { get; init; }
        public string? SortText { get; init; }
    }

    // Kind 0 es la combinación más grande, con su cantidad y sus textos; Kind 1, las personas sin un dato.
    private sealed class OfferCountProjection
    {
        public int Kind { get; init; }
        public Guid? PersonDataId { get; init; }
        public int Count { get; init; }
        public string? Label { get; init; }
    }

    private sealed class SortTextProjection
    {
        public Guid MemberId { get; init; }
        public string? Text { get; init; }
    }

    private sealed record OptionLabel(Guid Id, Guid CatalogId, string Text, bool IsActive);
}
