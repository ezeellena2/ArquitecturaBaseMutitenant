using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// Los conteos de «Filtros» (E15, B6 y precisión 7), con <see cref="FormRecordQueryFilters"/>: cada dimensión cuenta las respuestas
/// que cumplen todos los filtros menos el suyo. Las opciones salen de todas las respuestas del formulario (las históricas quedan, en
/// cero) y se cuentan en una consulta agrupada por dimensión, nunca una por opción; en «elegir varias» una respuesta cuenta en cada
/// opción que eligió.
/// </summary>
internal sealed partial class FormRecordReader
{
    public Task<int?> CountUnresolvedAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var actions = context.Set<FormActionExecution>().AsNoTracking().Where(action => action.TenantId == tenantId
            && action.DefinitionId == formId && action.State != FormActionExecutionState.NotApplicable);
        var current = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && record.DefinitionId == formId && record.SupersededAtUtc == null && record.VoidedAtUtc == null);
        var unresolved = FormRecordQueryFilters.UnresolvedRecordIds(context, tenantId, formId).Distinct()
            .Join(current, id => id, record => record.Id, (id, _) => id);
        return context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId && form.Id == formId)
            .Select(form => actions.Any() ? (int?)unresolved.Count() : null).SingleOrDefaultAsync(ct);
    }

    public Task<int> CountAsync(FormRecordQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.VersionIds.Count == 0
            ? Task.FromResult(0)
            : FormRecordQueryFilters.Filter(context, tenantContext.RequiredTenantId, query).CountAsync(ct);
    }

    public async Task<PagedResult<FormRecordFacetOptionRow>> ListFacetOptionsAsync(FormRecordQuery query,
        FormRecordFacetOptionsQuery options, PagedRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(page);
        if (query.VersionIds.Count == 0) return PagedResult.Empty<FormRecordFacetOptionRow>(page);

        var tenantId = tenantContext.RequiredTenantId;
        var dimension = options.Dimension;
        var universe = FormRecordQueryFilters.Records(context, tenantId, query);
        var matching = FormRecordQueryFilters.Filter(context, tenantId, query, dimension);
        var rows = dimension.Kind switch
        {
            FormRecordFacetKind.Company => Counted(Only(CompanyKeys(universe), options), CompanyKeys(matching)),
            FormRecordFacetKind.Respondent => Counted(Only(RespondentKeys(universe), options), RespondentKeys(matching)),
            FormRecordFacetKind.Field => CatalogOptions(tenantId, universe, matching, query, options),
            _ => throw new InvalidOperationException($"The {dimension.Kind} facet is counted by value, not paged in SQL."),
        };

        // La etiqueta sellada ("ChoiceLabel") se busca en la base, sin acentos ni mayúsculas, antes de contar y paginar. No tiene
        // índice trigram ni le hace falta (B12): compara solo las opciones de esta pregunta, que ya acota (TenantId, FieldId, ChoiceId).
        // «Sin empresa» primero; después las que más respuestas tienen y, con la misma cantidad, la más reciente.
        return await rows.ApplySearch(options.LabelSearch, row => row.Label)
            .OrderByDescending(row => row.Id == Guid.Empty).ThenByDescending(row => row.Count)
            .ThenByDescending(row => row.LastUtc).ThenBy(row => row.IsContact).ThenBy(row => row.Id)
            .Select(row => new FormRecordFacetOptionRow(row.Id == Guid.Empty ? null : row.Id, row.IsContact, row.Label, row.Retired,
                row.Count))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<IReadOnlyList<FormRecordFacetIdRow>> ListFacetIdsAsync(FormRecordQuery query, FormRecordFacetDimension dimension,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(dimension);
        if (query.VersionIds.Count == 0) return [];

        var universe = FormRecordQueryFilters.Records(context, tenantContext.RequiredTenantId, query);
        var keys = dimension.Kind switch
        {
            FormRecordFacetKind.Company => CompanyKeys(universe),
            FormRecordFacetKind.Respondent => RespondentKeys(universe),
            _ => throw new InvalidOperationException($"The {dimension.Kind} facet is not searched by name."),
        };
        return await keys.Where(key => key.Id != Guid.Empty)
            .Select(key => new { key.Id, key.IsContact }).Distinct()
            .Select(key => new FormRecordFacetIdRow(key.Id, key.IsContact)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormRecordFacetCountRow>> ListValueCountsAsync(FormRecordQuery query,
        FormRecordFacetDimension dimension, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(dimension);
        if (query.VersionIds.Count == 0) return [];

        var tenantId = tenantContext.RequiredTenantId;
        var matching = FormRecordQueryFilters.Filter(context, tenantId, query, dimension);
        if (dimension.Kind == FormRecordFacetKind.Channel)
        {
            return await matching.GroupBy(record => record.Channel)
                .Select(group => new FormRecordFacetCountRow(null, null, group.Count(), group.Key)).ToListAsync(ct);
        }

        if (dimension.Kind == FormRecordFacetKind.Version)
        {
            return await matching.GroupBy(record => record.VersionId)
                .Select(group => new FormRecordFacetCountRow(group.Key, null, group.Count(), null))
                .ToListAsync(ct);
        }

        var question = dimension.Question ?? throw new InvalidOperationException("Only a question is counted by its answers.");
        return await (from value in FacetValues(tenantId, question, query)
                      join record in matching on value.RecordId equals record.Id
                      select value)
            .GroupBy(value => new { value.ChoiceId, value.BoolValue })
            .Select(group => new FormRecordFacetCountRow(group.Key.ChoiceId, group.Key.BoolValue,
                group.Select(value => value.RecordId).Distinct().Count(), null))
            .ToListAsync(ct);
    }

    public async Task<FormRecordFieldCounts> CountFieldAsync(FormRecordQuery query, FormRecordFacetDimension dimension,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(dimension);
        var question = dimension.Question ?? throw new InvalidOperationException("Only a question has answered counts.");
        if (query.VersionIds.Count == 0) return new FormRecordFieldCounts(0, 0, 0);

        var tenantId = tenantContext.RequiredTenantId;
        var fieldId = question.FieldId;
        Guid[] askedIn = [.. question.AskedInVersionIds];
        var matching = FormRecordQueryFilters.Filter(context, tenantId, query, dimension);
        var answers = FacetValues(tenantId, question, null);
        return await Form(tenantId, query)
            .Select(_ => new FormRecordFieldCounts(
                matching.Count(),
                matching.Count(record => askedIn.Contains(record.VersionId) && !record.HiddenFieldIds.Contains(fieldId)
                    && answers.Any(value => value.RecordId == record.Id)),
                matching.Count(record => !askedIn.Contains(record.VersionId))))
            .FirstOrDefaultAsync(ct) ?? new FormRecordFieldCounts(0, 0, 0);
    }

    public async Task<FormRecordReceivedCounts> CountReceivedAsync(FormRecordQuery query, FormRecordReceivedRanges ranges,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(ranges);
        if (query.VersionIds.Count == 0) return new FormRecordReceivedCounts(0, 0, 0);

        var tenantId = tenantContext.RequiredTenantId;
        var matching = FormRecordQueryFilters.Filter(context, tenantId, query,
            new FormRecordFacetDimension(FormRecordFacetKeys.Received, FormRecordFacetKind.Received));
        var (today, week, month) = (ranges.Today, ranges.Last7Days, ranges.ThisMonth);
        return await Form(tenantId, query)
            .Select(_ => new FormRecordReceivedCounts(
                matching.Count(record => record.SubmittedAtUtc >= today.FromUtc && record.SubmittedAtUtc < today.ToUtc),
                matching.Count(record => record.SubmittedAtUtc >= week.FromUtc && record.SubmittedAtUtc < week.ToUtc),
                matching.Count(record => record.SubmittedAtUtc >= month.FromUtc && record.SubmittedAtUtc < month.ToUtc)))
            .FirstOrDefaultAsync(ct) ?? new FormRecordReceivedCounts(0, 0, 0);
    }

    // Una sola fila (el formulario) para pedir varios conteos en una consulta.
    private IQueryable<FormDefinition> Form(Guid tenantId, FormRecordQuery query)
    {
        var definitionId = query.DefinitionId;
        return context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId && form.Id == definitionId);
    }

    // Las opciones de una pregunta de catálogo: las que eligió alguna respuesta, con la etiqueta sellada más reciente. Retirada es la
    // opción a mano dada de baja o borrada, o cualquiera si el catálogo ya no existe.
    private IQueryable<FacetRow> CatalogOptions(Guid tenantId, IQueryable<FormRecord> universe, IQueryable<FormRecord> matching,
        FormRecordQuery query, FormRecordFacetOptionsQuery options)
    {
        var question = options.Dimension.Question ?? throw new InvalidOperationException("Only a question has catalog options.");
        var chosen = ChoiceKeys(universe, FacetValues(tenantId, question, null));
        var manualCatalogId = options.ManualCatalogId;
        var catalogMissing = options.CatalogMissing;
        var activeItems = context.Set<FormCatalogItem>().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.CatalogId == manualCatalogId && item.IsActive);
        return Counted(chosen, ChoiceKeys(matching, FacetValues(tenantId, question, query))).Select(row => new FacetRow
        {
            Id = row.Id,
            IsContact = row.IsContact,
            LastUtc = row.LastUtc,
            Count = row.Count,
            Label = chosen.Where(key => key.Id == row.Id).OrderByDescending(key => key.SubmittedAtUtc).ThenByDescending(key => key.RecordId)
                .Select(key => key.Label).FirstOrDefault(),
            Retired = catalogMissing || (manualCatalogId != null && !activeItems.Any(item => item.Id == row.Id)),
        });
    }

    private IQueryable<FacetValue> FacetValues(Guid tenantId, FormRecordSchemaQuestion question, FormRecordQuery? query)
    {
        var fieldId = question.FieldId;
        return question.RowsOf is { } blockId
            ? FormRecordQueryFilters.ItemFacetValues(context, tenantId, blockId, fieldId, query)
                .Select(value => new FacetValue
                {
                    RecordId = value.RecordId,
                    ChoiceId = value.ChoiceId,
                    BoolValue = value.BoolValue,
                    ChoiceLabel = value.ChoiceLabel,
                })
            : FormRecordQueryFilters.Values(context, tenantId).Where(value => value.FieldId == fieldId)
                .Select(value => new FacetValue
                {
                    RecordId = value.RecordId,
                    ChoiceId = value.ChoiceId,
                    BoolValue = value.BoolValue,
                    ChoiceLabel = value.ChoiceLabel,
                });
    }

    private static IQueryable<FacetKey> ChoiceKeys(IQueryable<FormRecord> records, IQueryable<FacetValue> values) =>
        from value in values.Where(value => value.ChoiceId != null)
        join record in records on value.RecordId equals record.Id
        select new FacetKey
        {
            Id = value.ChoiceId!.Value,
            IsContact = false,
            RecordId = record.Id,
            SubmittedAtUtc = record.SubmittedAtUtc,
            Label = value.ChoiceLabel,
        };

    // EF compone sobre FacetKey y FacetRow solo con los miembros asignados en la proyección: cada una los asigna todos.

    // Una respuesta por cada empresa de quien la cargó, o una sola con Guid.Empty si no tenía ninguna («Sin empresa»).
    private static IQueryable<FacetKey> CompanyKeys(IQueryable<FormRecord> records) =>
        from record in records
        from companyId in record.RespondentCompanyIds.Select(id => (Guid?)id).DefaultIfEmpty()
        select new FacetKey
        {
            Id = companyId ?? Guid.Empty,
            IsContact = false,
            RecordId = record.Id,
            SubmittedAtUtc = record.SubmittedAtUtc,
            Label = null,
        };

    // La cuenta del empleado o el contacto del cliente; una cuenta ya borrada no tiene id y no se puede elegir.
    private static IQueryable<FacetKey> RespondentKeys(IQueryable<FormRecord> records) => records
        .Where(record => (record.RespondentKind == FormRespondentKind.Member && record.RespondentUserId != null)
            || (record.RespondentKind == FormRespondentKind.Contact && record.RespondentContactId != null))
        .Select(record => new FacetKey
        {
            Id = record.RespondentKind == FormRespondentKind.Member ? record.RespondentUserId!.Value : record.RespondentContactId!.Value,
            IsContact = record.RespondentKind == FormRespondentKind.Contact,
            RecordId = record.Id,
            SubmittedAtUtc = record.SubmittedAtUtc,
            Label = null,
        });

    // Lo que encontró buscar por nombre: las empresas o las cuentas en OnlyIds y los clientes en OnlyContactIds.
    private static IQueryable<FacetKey> Only(IQueryable<FacetKey> keys, FormRecordFacetOptionsQuery options)
    {
        if (options.OnlyIds is null && options.OnlyContactIds is null) return keys;
        Guid[] ids = [.. options.OnlyIds ?? new HashSet<Guid>()];
        Guid[] contactIds = [.. options.OnlyContactIds ?? new HashSet<Guid>()];
        return keys.Where(key => (!key.IsContact && ids.Contains(key.Id)) || (key.IsContact && contactIds.Contains(key.Id)));
    }

    // Cada opción del universo con la última vez que apareció y cuántas respuestas que cumplen los demás filtros la tienen.
    private static IQueryable<FacetRow> Counted(IQueryable<FacetKey> universe, IQueryable<FacetKey> matching)
    {
        var options = universe.GroupBy(key => new { key.Id, key.IsContact })
            .Select(group => new { group.Key.Id, group.Key.IsContact, LastUtc = group.Max(key => key.SubmittedAtUtc) });
        var counts = matching.GroupBy(key => new { key.Id, key.IsContact })
            .Select(group => new { group.Key.Id, group.Key.IsContact, Count = group.Select(key => key.RecordId).Distinct().Count() });
        return from option in options
               join found in counts on new { option.Id, option.IsContact } equals new { found.Id, found.IsContact } into counted
               from found in counted.DefaultIfEmpty()
               select new FacetRow
               {
                   Id = option.Id,
                   IsContact = option.IsContact,
                   LastUtc = option.LastUtc,
                   Count = (int?)found.Count ?? 0,
                   Label = null,
                   Retired = false,
               };
    }

    /// <summary>Una respuesta con la opción de una dimensión: la empresa, la persona o la opción elegida.</summary>
    private sealed class FacetKey
    {
        public Guid Id { get; init; }
        public bool IsContact { get; init; }
        public Guid RecordId { get; init; }
        public DateTime SubmittedAtUtc { get; init; }
        public string? Label { get; init; }
    }

    /// <summary>Una opción con lo que la ordena: cuántas respuestas la tienen y la última vez que apareció.</summary>
    private sealed class FacetRow
    {
        public Guid Id { get; init; }
        public bool IsContact { get; init; }
        public DateTime LastUtc { get; init; }
        public int Count { get; init; }
        public string? Label { get; init; }
        public bool Retired { get; init; }
    }

    private sealed class FacetValue
    {
        public Guid RecordId { get; init; }
        public Guid? ChoiceId { get; init; }
        public bool? BoolValue { get; init; }
        public string? ChoiceLabel { get; init; }
    }
}
