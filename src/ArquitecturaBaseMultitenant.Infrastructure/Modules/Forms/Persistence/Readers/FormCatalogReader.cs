using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Proyecta los catálogos de la organización activa y sus opciones, con orden estable y búsqueda sin acentos.</summary>
internal sealed class FormCatalogReader(ApplicationDbContext context, ITenantContext tenantContext) : IFormCatalogReader
{
    private const string UuidPattern = "^([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|[0-9a-f]{32})$";
    private static readonly string ManualSource = nameof(FormCatalogSource.Manual);
    private static readonly string MembersSource = nameof(FormCatalogSource.Members);
    private static readonly string ContactsSource = nameof(FormCatalogSource.Contacts);

    // El origen y el tipo ordenan por su orden, con el CASE del enum (264). Las opciones son las de uno a mano: los demás no
    // tienen cuenta y quedan al final. El estado replica FormCatalog.UnusableReason en SQL: 0 activo y usable, 1 no usable
    // (sin opciones activas, sin canal, versión vieja o rol/empresa borrados) y 2 dado de baja.
    private static readonly SortMap<CatalogProjection> Sort = new()
    {
        ["name"] = catalog => catalog.Name,
        ["source"] = catalog => catalog.Source,
        ["valueType"] = catalog => catalog.ValueType,
        ["optionsCount"] = catalog => catalog.OptionsCount,
        ["usedByCount"] = catalog => catalog.UsedByCount,
        ["status"] = catalog => catalog.Status,
    };

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<PagedResult<FormCatalogStoredRow>> ListAsync(ListFormCatalogsRequest request, bool contactsChannelAvailable,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        var catalogs = context.Set<FormCatalog>().AsNoTracking().Where(catalog => catalog.TenantId == tenantId)
            .ApplySearch(request.Search, catalog => catalog.Name);
        catalogs = request.Source switch
        {
            FormCatalogSourceFilter.Manual => catalogs.Where(catalog => catalog.Source == FormCatalogSource.Manual),
            FormCatalogSourceFilter.Members => catalogs.Where(catalog => catalog.Source == FormCatalogSource.Members),
            FormCatalogSourceFilter.Contacts => catalogs.Where(catalog => catalog.Source == FormCatalogSource.Contacts),
            _ => catalogs,
        };
        catalogs = request.Status switch
        {
            FormCatalogStatusFilter.Active => catalogs.Where(catalog => catalog.IsActive),
            FormCatalogStatusFilter.Inactive => catalogs.Where(catalog => !catalog.IsActive),
            _ => catalogs,
        };
        var sort = SortDescriptor.Parse(request.Sort);
        var projected = string.Equals(sort?.Field, "status", StringComparison.OrdinalIgnoreCase)
            ? ProjectWithStatus(tenantId, catalogs, contactsChannelAvailable)
            : string.Equals(sort?.Field, "usedByCount", StringComparison.OrdinalIgnoreCase)
                ? ProjectWithUsedBy(tenantId, catalogs)
                : Project(tenantId, catalogs);
        var page = await projected
            .ApplySort(sort, Sort, DefaultSort, catalog => catalog.Id)
            .ToPagedResultAsync(request, ct);
        return page.Map(ToSummary);
    }

    public async Task<FormCatalogFilterCountsResponse> CountFiltersAsync(CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var counts = await context.Set<FormCatalog>().AsNoTracking().Where(catalog => catalog.TenantId == tenantId)
            .GroupBy(catalog => catalog.IsActive).Select(group => new { IsActive = group.Key, Count = group.Count() })
            .ToListAsync(ct);
        return new FormCatalogFilterCountsResponse(counts.Sum(row => row.Count), counts.Where(row => row.IsActive).Sum(row => row.Count));
    }

    public async Task<FormCatalogStoredRow?> FindAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var catalogs = context.Set<FormCatalog>().AsNoTracking().Where(catalog => catalog.TenantId == tenantId && catalog.Id == catalogId);
        var row = await Project(tenantId, catalogs).SingleOrDefaultAsync(ct);
        return row is null ? null : ToSummary(row);
    }

    public async Task<FormCatalogFieldsRow?> FindFieldsAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var stored = await context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && catalog.Id == catalogId)
            .Select(catalog => new { catalog.FieldsJson, catalog.Presentation })
            .SingleOrDefaultAsync(ct);
        if (stored is null) return null;
        if (FormCatalogField.ListFromJson(stored.FieldsJson).Count == 0)
            return new FormCatalogFieldsRow(stored.FieldsJson, stored.Presentation, new Dictionary<string, int>());

        // Las opciones con valor de cada clave, activas y dadas de baja, en una sola pasada por las del catálogo.
        var counts = await context.Database.SqlQuery<ValuesCountProjection>($"""
            SELECT value.key AS "Key", count(*)::int AS "Count"
            FROM tenant."FormCatalogItems" AS item
            CROSS JOIN LATERAL jsonb_each_text(item."FieldValuesJson") AS value(key, text)
            WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {catalogId} AND value.text <> ''
            GROUP BY value.key
            """).ToListAsync(ct);
        return new FormCatalogFieldsRow(stored.FieldsJson, stored.Presentation,
            counts.ToDictionary(row => row.Key, row => row.Count, StringComparer.Ordinal));
    }

    public async Task<FormCatalogPresentationRow?> FindPresentationAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && catalog.Id == catalogId)
            .Select(catalog => new FormCatalogPresentationRow(catalog.FieldsJson, catalog.Presentation))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<FormCatalogFieldSourceRow>> ListFieldSourcesAsync(IReadOnlyCollection<Guid> catalogIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogIds);
        if (catalogIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && catalogIds.Contains(catalog.Id))
            .Select(catalog => new FormCatalogFieldSourceRow(catalog.Id, catalog.Name, catalog.Source, catalog.IsActive, catalog.ValueType))
            .ToListAsync(ct);
    }

    public async Task<PagedResult<FormCatalogItemRow>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        // Los valores de cada opción se guardan por la clave del campo, y el contrato los da por su identidad: solo los activos.
        var fieldsJson = await context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && catalog.Id == catalogId)
            .Select(catalog => catalog.FieldsJson)
            .SingleOrDefaultAsync(ct);
        var fieldIds = (fieldsJson is null ? [] : FormCatalogField.ListFromJson(fieldsJson))
            .Where(field => field.IsActive).ToDictionary(field => field.Key, field => field.Id, StringComparer.Ordinal);
        var all = context.Set<FormCatalogItem>().AsNoTracking().Where(item => item.TenantId == tenantId && item.CatalogId == catalogId);
        var items = all.ApplySearch(request.Search, item => item.Text, item => item.Code);
        items = request.Status switch
        {
            FormCatalogStatusFilter.Active => items.Where(item => item.IsActive),
            FormCatalogStatusFilter.Inactive => items.Where(item => !item.IsActive),
            _ => items,
        };
        // ids nombra las opciones de una fuente, activas o dadas de baja: una que no es de este catálogo no viene.
        if (request.Ids is { Count: > 0 })
        {
            var ids = request.Ids.ToArray();
            items = items.Where(item => ids.Contains(item.Id));
        }

        // Un texto repetido avisa sin frenar: otra opción del catálogo con el mismo texto, sin distinguir mayúsculas. EF lo
        // traduce a lower() de PostgreSQL, como ApplySearch: la cultura del proceso no interviene. Se busca después, solo para los
        // textos de la página y en una sola pasada: calcularlo en cada fila recorría el catálogo entero por cada opción salteada.
#pragma warning disable CA1304, CA1311, CA1862
        var page = await items.OrderBy(item => item.Position).ThenBy(item => item.Id)
            .Select(item => new ListedItemProjection
            {
                Item = new ItemProjection
                {
                    Id = item.Id,
                    Code = item.Code,
                    CodeNormalized = item.CodeNormalized,
                    Text = item.Text,
                    Detail = item.Detail,
                    DateValue = item.DateValue,
                    NumberValue = item.NumberValue,
                    Position = item.Position,
                    IsActive = item.IsActive,
                    FieldValuesJson = item.FieldValuesJson,
                },
                LowerText = item.Text.ToLower(),
            })
            .ToPagedResultAsync(request, ct);
        var lowerTexts = page.Items.Select(row => row.LowerText).Distinct(StringComparer.Ordinal).ToArray();
        HashSet<string> repeated = lowerTexts.Length == 0 ? [] : (await all.Where(item => lowerTexts.Contains(item.Text.ToLower()))
            .GroupBy(item => item.Text.ToLower()).Where(group => group.Count() > 1).Select(group => group.Key).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
#pragma warning restore CA1304, CA1311, CA1862
        return page.Map(row => new FormCatalogItemRow(row.Item.Id, row.Item.Code, row.Item.Text, row.Item.Detail,
            FormCatalogValueText.Of(row.Item.DateValue, row.Item.NumberValue), row.Item.Position, row.Item.IsActive,
            repeated.Contains(row.LowerText), FieldsOf(row.Item.FieldValuesJson, fieldIds), null));
    }

    /// <summary>Los valores de una opción por la identidad de su campo, sin los de los campos quitados.</summary>
    private static IReadOnlyDictionary<Guid, System.Text.Json.JsonElement> FieldsOf(string fieldValuesJson,
        Dictionary<string, Guid> fieldIds)
    {
        if (fieldIds.Count == 0) return FormCatalogItemRow.NoFields;
        var values = FormCatalogItem.FieldValuesFromJson(fieldValuesJson);
        if (values.Count == 0) return FormCatalogItemRow.NoFields;
        return values.Where(value => fieldIds.ContainsKey(value.Key)).ToDictionary(value => fieldIds[value.Key], value => value.Value);
    }

    public async Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemBatchAsync(Guid catalogId, int? afterPosition, int take,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(take);
        var items = Items(catalogId);
        if (afterPosition is { } after) items = items.Where(item => item.Position > after);
        return await Stored(items.OrderBy(item => item.Position).Take(take)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormCatalogStoredItemRow>> ListActiveItemBatchAsync(Guid catalogId,
        IReadOnlyCollection<string> fieldKeys, int? afterPosition, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fieldKeys);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(take);
        string[] keys = [.. fieldKeys.Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.Ordinal)];
        if (keys.Length == 0)
        {
            var items = Items(catalogId).Where(item => item.IsActive);
            if (afterPosition is { } after) items = items.Where(item => item.Position > after);
            return await items.OrderBy(item => item.Position).Take(take)
                .Select(item => new FormCatalogStoredItemRow(item.Id, item.Code, item.CodeNormalized, item.Text, item.Detail,
                    FormCatalogValueText.Of(item.DateValue, item.NumberValue), item.Position, item.IsActive, "{}"))
                .ToListAsync(ct);
        }

        // Solo las claves pedidas de cada opción, armadas en la base: el jsonb entero no sale. Las posiciones empiezan en 0, así que
        // -1 es «desde la primera».
        var tenantId = tenantContext.RequiredTenantId;
        var afterOrStart = afterPosition ?? -1;
        var rows = await context.Database.SqlQuery<ItemProjection>($"""
            SELECT item."Id", item."Code", item."CodeNormalized", item."Text", item."Detail", item."DateValue", item."NumberValue",
                item."Position", item."IsActive",
                COALESCE((
                    SELECT jsonb_object_agg(wanted.key, item."FieldValuesJson" -> wanted.key)
                    FROM unnest({keys}::text[]) AS wanted(key)
                    WHERE jsonb_exists(item."FieldValuesJson", wanted.key)
                ), jsonb_build_object())::text AS "FieldValuesJson"
            FROM tenant."FormCatalogItems" AS item
            WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {catalogId} AND item."IsActive" AND item."Position" > {afterOrStart}
            ORDER BY item."Position"
            LIMIT {take}
            """).ToListAsync(ct);
        return [.. rows.Select(row => row.ToStored())];
    }

    // Filtra en la base, antes del tope: el GIN jsonb_path_ops de FieldValuesJson resuelve el @>, y del jsonb solo salen las claves
    // pedidas, como en el lote sin filtro.
    public async Task<IReadOnlyList<FormCatalogStoredItemRow>> ListMatchingActiveItemBatchAsync(Guid catalogId,
        IReadOnlyCollection<string> fieldKeys, string match, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fieldKeys);
        ArgumentException.ThrowIfNullOrWhiteSpace(match);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(take);
        string[] keys = [.. fieldKeys.Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.Ordinal)];
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Database.SqlQuery<ItemProjection>($"""
            SELECT item."Id", item."Code", item."CodeNormalized", item."Text", item."Detail", item."DateValue", item."NumberValue",
                item."Position", item."IsActive",
                COALESCE((
                    SELECT jsonb_object_agg(wanted.key, item."FieldValuesJson" -> wanted.key)
                    FROM unnest({keys}::text[]) AS wanted(key)
                    WHERE jsonb_exists(item."FieldValuesJson", wanted.key)
                ), jsonb_build_object())::text AS "FieldValuesJson"
            FROM tenant."FormCatalogItems" AS item
            WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {catalogId} AND item."IsActive"
                AND item."FieldValuesJson" @> {match}::jsonb
            ORDER BY item."Position"
            LIMIT {take}
            """).ToListAsync(ct);
        return [.. rows.Select(row => row.ToStored())];
    }

    public async Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0) return [];
        return await Stored(Items(catalogId).Where(item => itemIds.Contains(item.Id)).OrderBy(item => item.Position)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> optionIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(optionIds);
        if (optionIds.Count == 0) return [];
        return await Options(Items(catalogId).Where(item => optionIds.Contains(item.Id)).OrderBy(item => item.Position)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionBatchAsync(Guid catalogId, int? afterPosition, int take,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(take);
        var items = Items(catalogId);
        if (afterPosition is { } after) items = items.Where(item => item.Position > after);
        return await Options(items.OrderBy(item => item.Position).Take(take)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByCodesAsync(Guid catalogId,
        IReadOnlyCollection<string> normalizedCodes, CancellationToken ct)
    {
        string[] codes = Keys(normalizedCodes);
        if (codes.Length == 0) return [];
        return await Options(Items(catalogId).Where(item => codes.Contains(item.CodeNormalized)).OrderBy(item => item.Position))
            .ToListAsync(ct);
    }

    // Una sola pasada por las opciones activas de la fuente (a lo sumo 10.000, con el índice del catálogo), para todas las claves:
    // el índice de trigramas del texto es de todas las organizaciones, y con textos comunes cada búsqueda por clave recorría más
    // que la fuente entera. Se compara en mayúsculas porque la clave es el texto en mayúsculas: en minúsculas, «µ» y la «Μ» de la
    // clave no vuelven iguales. Quedan hasta dos por cada forma exacta del texto, así un texto que nombran dos activas sigue
    // siendo ambiguo aunque venga alguna de más (una «ß» se parece a «ss» en mayúsculas).
    public async Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByTextsAsync(Guid catalogId,
        IReadOnlyCollection<string> normalizedTexts, CancellationToken ct)
    {
        string[] keys = Keys(normalizedTexts);
        if (keys.Length == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Database.SqlQuery<OptionProjection>($"""
            SELECT found."Id", found."Code", found."CodeNormalized", found."Text", found."Position", found."IsActive"
            FROM (
                SELECT item."Id", item."Code", item."CodeNormalized", item."Text", item."Position", item."IsActive",
                    row_number() OVER (PARTITION BY normalize(item."Text", NFC) ORDER BY item."Position", item."Id") AS "Rank"
                FROM tenant."FormCatalogItems" AS item
                WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {catalogId} AND item."IsActive"
                    AND normalize(upper(normalize(item."Text", NFC)), NFC) IN (
                        SELECT normalize(upper(wanted."Key"), NFC) FROM unnest({keys}::text[]) AS wanted("Key"))
            ) AS found
            WHERE found."Rank" <= 2
            ORDER BY found."Position", found."Id"
            """).ToListAsync(ct);
        return [.. rows.Select(row => row.ToOption())];
    }

    public async Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByCodesAsync(Guid catalogId,
        IReadOnlyCollection<string> normalizedCodes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(normalizedCodes);
        if (normalizedCodes.Count == 0) return [];
        return await Stored(Items(catalogId).Where(item => normalizedCodes.Contains(item.CodeNormalized)).OrderBy(item => item.Position))
            .ToListAsync(ct);
    }

    // Una búsqueda por fila de unnest y, para cada una, sus parecidos como los busca ListItemsAsync (ApplySearch: sin acentos ni
    // mayúsculas, con los comodines escapados), por posición y con su tope, en una sola consulta.
    public async Task<IReadOnlyList<FormCatalogItemCandidateRow>> ListItemCandidatesAsync(Guid catalogId,
        IReadOnlyCollection<string> searches, int perSearch, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(searches);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perSearch);
        string[] distinct = [.. searches.Where(search => !string.IsNullOrWhiteSpace(search)).Distinct(StringComparer.Ordinal)];
        if (distinct.Length == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        string[] patterns = [.. distinct.Select(search => $"%{QueryableExtensions.EscapeLike(search.Trim())}%")];
        var rows = await context.Database.SqlQuery<CandidateProjection>($"""
            SELECT wanted."Search", found."Id", found."Code", found."Text"
            FROM unnest({distinct}::text[], {patterns}::text[]) AS wanted("Search", "Pattern")
            CROSS JOIN LATERAL (
                SELECT item."Id", item."Code", item."Text", item."Position"
                FROM tenant."FormCatalogItems" AS item
                WHERE item."TenantId" = {tenantId} AND item."CatalogId" = {catalogId}
                    AND (public.f_unaccent(lower(item."Text")) LIKE public.f_unaccent(lower(wanted."Pattern")) ESCAPE '\'
                        OR public.f_unaccent(lower(item."Code")) LIKE public.f_unaccent(lower(wanted."Pattern")) ESCAPE '\')
                ORDER BY item."Position", item."Id"
                LIMIT {perSearch}) AS found
            ORDER BY wanted."Search", found."Position", found."Id"
            """).ToListAsync(ct);
        return [.. rows.Select(row => new FormCatalogItemCandidateRow(row.Search, row.Id, row.Code, row.Text))];
    }

    // Las claves sin vacías ni repetidas, normalizadas como el código (FormCatalogItem.NormalizeCode).
    private static string[] Keys(IReadOnlyCollection<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return [.. keys.Where(key => !string.IsNullOrWhiteSpace(key)).Select(FormCatalogItem.NormalizeCode)
            .Distinct(StringComparer.Ordinal)];
    }

    private IQueryable<FormCatalogItem> Items(Guid catalogId)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormCatalogItem>().AsNoTracking().Where(item => item.TenantId == tenantId && item.CatalogId == catalogId);
    }

    // La fila en la consulta, sin cargar la entidad: solo sus columnas, el valor canónico armado con las dos del valor y los valores
    // de sus campos (E13).
    private static IQueryable<FormCatalogStoredItemRow> Stored(IQueryable<FormCatalogItem> items) =>
        items.Select(item => new FormCatalogStoredItemRow(item.Id, item.Code, item.CodeNormalized, item.Text, item.Detail,
            FormCatalogValueText.Of(item.DateValue, item.NumberValue), item.Position, item.IsActive, item.FieldValuesJson));

    // Una opción de la fuente de un campo «De un catálogo» (E13): sin el detalle, el valor ni el jsonb de los valores de sus campos.
    private static IQueryable<FormCatalogOptionRow> Options(IQueryable<FormCatalogItem> items) =>
        items.Select(item => new FormCatalogOptionRow(item.Id, item.Code, item.CodeNormalized, item.Text, item.Position, item.IsActive));

    // Sin ordenar por estado ni por Lo usan, esas columnas no se calculan: se resuelven al leer solo las filas de la página.
    private IQueryable<CatalogProjection> Project(Guid tenantId, IQueryable<FormCatalog> catalogs) =>
        Project(tenantId, catalogs.Select(catalog => new CatalogWithStatus { Catalog = catalog, Status = 0, UsedByCount = 0 }));

    private IQueryable<CatalogProjection> ProjectWithStatus(Guid tenantId, IQueryable<FormCatalog> catalogs,
        bool contactsChannelAvailable) =>
        Project(tenantId, from catalog in catalogs
                          join status in CatalogStatuses(tenantId, contactsChannelAvailable) on catalog.Id equals status.Id
                          select new CatalogWithStatus { Catalog = catalog, Status = status.Status, UsedByCount = 0 });

    private IQueryable<CatalogProjection> ProjectWithUsedBy(Guid tenantId, IQueryable<FormCatalog> catalogs) =>
        Project(tenantId, from catalog in catalogs
                          join used in CatalogUsedByCounts(tenantId) on catalog.Id equals used.Id
                          select new CatalogWithStatus
                          {
                              Catalog = catalog,
                              Status = 0,
                              UsedByCount = used.UsedByCount,
                          });

    private IQueryable<CatalogProjection> Project(Guid tenantId, IQueryable<CatalogWithStatus> catalogs) =>
        catalogs.Select(row => new CatalogProjection
        {
            Id = row.Catalog.Id,
            Name = row.Catalog.Name,
            Description = row.Catalog.Description,
            Source = row.Catalog.Source,
            ValueType = row.Catalog.ValueType,
            Filters = row.Catalog.Filters,
            IsActive = row.Catalog.IsActive,
            TotalItems = context.Set<FormCatalogItem>().Count(item => item.TenantId == tenantId && item.CatalogId == row.Catalog.Id),
            ActiveItems = context.Set<FormCatalogItem>()
                .Count(item => item.TenantId == tenantId && item.CatalogId == row.Catalog.Id && item.IsActive),
            OptionsCount = row.Catalog.Source == FormCatalogSource.Manual
                ? context.Set<FormCatalogItem>().Count(item => item.TenantId == tenantId && item.CatalogId == row.Catalog.Id)
                : null,
            UsedByCount = row.UsedByCount,
            Status = row.Status,
            ModifiedAtUtc = row.Catalog.ModifiedAtUtc ?? row.Catalog.CreatedAtUtc,
            ModifiedBy = row.Catalog.ModifiedBy ?? row.Catalog.CreatedBy,
            Version = row.Catalog.Version,
        });

    private IQueryable<CatalogUsedByProjection> CatalogUsedByCounts(Guid tenantId) =>
        context.Database.SqlQuery<CatalogUsedByProjection>($"""
            SELECT
                c."Id" AS "Id",
                COALESCE(counts.used_by_count, 0)::int AS "UsedByCount"
            FROM tenant."FormCatalogs" AS c
            LEFT JOIN (
                SELECT
                    u.catalog_id,
                    count(DISTINCT u.form_id)::int AS used_by_count
                FROM (
                    SELECT
                        CASE WHEN btrim(q ->> 'catalogId') ~* {UuidPattern} THEN btrim(q ->> 'catalogId')::uuid ELSE NULL END AS catalog_id,
                        d."Id" AS form_id
                    FROM tenant."FormDefinitions" AS d
                    CROSS JOIN LATERAL jsonb_array_elements(
                        CASE WHEN jsonb_typeof(d."Draft" -> 'questions') = 'array'
                            THEN d."Draft" -> 'questions' ELSE '[]'::jsonb END
                    ) AS q
                    WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted" AND (q ->> 'catalogId') IS NOT NULL
                    UNION
                    SELECT
                        CASE WHEN btrim(q ->> 'catalogId') ~* {UuidPattern} THEN btrim(q ->> 'catalogId')::uuid ELSE NULL END AS catalog_id,
                        d."Id" AS form_id
                    FROM tenant."FormDefinitions" AS d
                    INNER JOIN tenant."FormDefinitionStates" AS s
                        ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id"
                    INNER JOIN tenant."FormVersions" AS v
                        ON v."TenantId" = s."TenantId" AND v."Id" = s."ActiveVersionId"
                    CROSS JOIN LATERAL jsonb_array_elements(
                        CASE WHEN jsonb_typeof(v."Questions") = 'array'
                            THEN v."Questions" ELSE '[]'::jsonb END
                    ) AS q
                    WHERE d."TenantId" = {tenantId} AND NOT d."IsDeleted" AND (q ->> 'catalogId') IS NOT NULL
                ) AS u
                WHERE u.catalog_id IS NOT NULL
                GROUP BY u.catalog_id
            ) AS counts ON counts.catalog_id = c."Id"
            WHERE c."TenantId" = {tenantId}
            """);

    /// <summary>
    /// Calcula en PostgreSQL el orden por estado de cada catálogo de la organización (0 activo y usable, 1 no se puede usar,
    /// 2 dado de baja), siguiendo las mismas ramas que <see cref="FormCatalog.UnusableReason(FormCatalogState, int, int, bool, bool, bool)"/>.
    /// </summary>
    private IQueryable<CatalogStatusProjection> CatalogStatuses(Guid tenantId, bool contactsChannelAvailable) =>
        context.Database.SqlQuery<CatalogStatusProjection>($"""
            SELECT
                c."Id" AS "Id",
                CASE
                    WHEN NOT c."IsActive" THEN 2
                    WHEN c."Source" = {ManualSource} THEN
                        CASE WHEN EXISTS (
                            SELECT 1 FROM tenant."FormCatalogItems" AS item
                            WHERE item."TenantId" = {tenantId} AND item."CatalogId" = c."Id" AND item."IsActive"
                        ) THEN 0 ELSE 1 END
                    WHEN c."Source" = {ContactsSource} THEN
                        CASE WHEN {contactsChannelAvailable}
                            AND c."Filters" IS NOT NULL
                            AND (c."Filters" -> 'sourceVersion') = to_jsonb({ContactsCatalogSource.Version})
                        THEN 0 ELSE 1 END
                    WHEN c."Source" = {MembersSource} THEN
                        CASE WHEN c."Filters" IS NOT NULL
                            AND (c."Filters" -> 'sourceVersion') = to_jsonb({MembersCatalogSource.Version})
                            AND NOT EXISTS (
                                SELECT 1
                                FROM jsonb_array_elements(
                                    CASE WHEN jsonb_typeof(c."Filters" -> 'conditions') = 'array'
                                        THEN c."Filters" -> 'conditions' ELSE '[]'::jsonb END
                                ) AS cond
                                CROSS JOIN LATERAL jsonb_array_elements_text(
                                    CASE WHEN jsonb_typeof(cond -> 'values') = 'array'
                                        THEN cond -> 'values' ELSE '[]'::jsonb END
                                ) AS val
                                WHERE cond ->> 'column' = {MembersCatalogSource.Role}
                                  AND NOT EXISTS (
                                      SELECT 1 FROM tenant."Roles" AS role
                                      WHERE role."TenantId" = {tenantId}
                                        AND role."Id" = CASE
                                            WHEN btrim(val) ~* {UuidPattern} THEN btrim(val)::uuid
                                            ELSE NULL
                                        END
                                  )
                            )
                            AND NOT EXISTS (
                                SELECT 1
                                FROM jsonb_array_elements(
                                    CASE WHEN jsonb_typeof(c."Filters" -> 'conditions') = 'array'
                                        THEN c."Filters" -> 'conditions' ELSE '[]'::jsonb END
                                ) AS cond
                                CROSS JOIN LATERAL jsonb_array_elements_text(
                                    CASE WHEN jsonb_typeof(cond -> 'values') = 'array'
                                        THEN cond -> 'values' ELSE '[]'::jsonb END
                                ) AS val
                                WHERE cond ->> 'column' = {MembersCatalogSource.Company}
                                  AND NOT EXISTS (
                                      SELECT 1 FROM tenant."Companies" AS company
                                      WHERE company."TenantId" = {tenantId}
                                        AND company."Id" = CASE
                                            WHEN btrim(val) ~* {UuidPattern} THEN btrim(val)::uuid
                                            ELSE NULL
                                        END
                                  )
                            )
                        THEN 0 ELSE 1 END
                    ELSE 0
                END AS "Status"
            FROM tenant."FormCatalogs" AS c
            WHERE c."TenantId" = {tenantId}
            """);

    private static FormCatalogStoredRow ToSummary(CatalogProjection row) => new(row.Id, row.Name, row.Description, row.Source,
        row.ValueType, row.Filters is null ? null : Domain.Forms.FormCatalogFilters.FromJson(row.Filters), row.IsActive, row.TotalItems,
        row.ActiveItems, DateTime.SpecifyKind(row.ModifiedAtUtc, DateTimeKind.Utc), row.ModifiedBy, row.Version);

    /// <summary>Un catálogo con lo que se ordena y se cuenta en la base.</summary>
    private sealed class CatalogProjection
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
        public FormCatalogSource Source { get; init; }
        public FormCatalogValueType ValueType { get; init; }
        public string? Filters { get; init; }
        public bool IsActive { get; init; }
        public int TotalItems { get; init; }
        public int ActiveItems { get; init; }
        public int? OptionsCount { get; init; }
        public int UsedByCount { get; init; }
        public int Status { get; init; }
        public DateTime ModifiedAtUtc { get; init; }
        public Guid? ModifiedBy { get; init; }
        public uint Version { get; init; }
    }

    /// <summary>Una opción con sus columnas, como la proyecta EF o la devuelve el SQL de las presentaciones.</summary>
    private sealed class ItemProjection
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = null!;
        public string CodeNormalized { get; init; } = null!;
        public string Text { get; init; } = null!;
        public string? Detail { get; init; }
        public DateOnly? DateValue { get; init; }
        public decimal? NumberValue { get; init; }
        public int Position { get; init; }
        public bool IsActive { get; init; }
        public string FieldValuesJson { get; init; } = null!;

        public FormCatalogStoredItemRow ToStored() => new(Id, Code, CodeNormalized, Text, Detail,
            FormCatalogValueText.Of(DateValue, NumberValue), Position, IsActive, FieldValuesJson);
    }

    /// <summary>Una opción de la página con su texto en minúsculas, para avisar si se repite.</summary>
    private sealed class ListedItemProjection
    {
        public ItemProjection Item { get; init; } = null!;
        public string LowerText { get; init; } = null!;
    }

    /// <summary>Un parecido de una búsqueda, como lo devuelve el SQL.</summary>
    private sealed class ValuesCountProjection
    {
        public string Key { get; init; } = null!;
        public int Count { get; init; }
    }

    private sealed class CatalogStatusProjection
    {
        public Guid Id { get; init; }
        public int Status { get; init; }
    }

    private sealed class CatalogUsedByProjection
    {
        public Guid Id { get; init; }
        public int UsedByCount { get; init; }
    }

    /// <summary>El catálogo con su orden por estado o por «Lo usan», para armar las proyecciones del listado con una sola.</summary>
    private sealed class CatalogWithStatus
    {
        public FormCatalog Catalog { get; init; } = null!;
        public int Status { get; init; }
        public int UsedByCount { get; init; }
    }

    private sealed class CandidateProjection
    {
        public string Search { get; init; } = null!;
        public Guid Id { get; init; }
        public string Code { get; init; } = null!;
        public string Text { get; init; } = null!;
    }

    /// <summary>Una opción de una fuente, como la devuelve el SQL de la búsqueda por texto.</summary>
    private sealed class OptionProjection
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = null!;
        public string CodeNormalized { get; init; } = null!;
        public string Text { get; init; } = null!;
        public int Position { get; init; }
        public bool IsActive { get; init; }

        public FormCatalogOptionRow ToOption() => new(Id, Code, CodeNormalized, Text, Position, IsActive);
    }
}
