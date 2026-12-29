using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Resuelve los nombres del informe a partir de las respuestas ya filtradas.</summary>
internal sealed partial class FormSubmissionDatasetSource
{
    private IQueryable<FormRecord>? _namedRecords;

    protected override void OnRowsFiltered(IQueryable<Row> rows) => _namedRecords = rows.Select(row => row.Record);

    protected override ReportResult Mask(ReportPlan plan, ReportResult report)
    {
        if (_resolved is not { } resolved) return report;
        var savedLabels = resolved.Fields.Where(field => field.Kind == FormSubmissionReportFields.FieldKind.CatalogChoice)
            .Select(field => field.Key).ToHashSet(StringComparer.Ordinal);
        var masked = plan.Query.GroupBy.Select((group, index) => (group.Dimension, Index: index))
            .Where(group => savedLabels.Contains(group.Dimension)).Select(group => group.Index).ToArray();
        if (masked.Length == 0 || report.Rows.Count == 0) return report;

        var rows = report.Rows.Select(row => row.ToArray()).ToArray();
        foreach (var index in masked)
        {
            // El snapshot histórico solo trae el texto. Cada grupo tiene una clave válida únicamente en este resultado.
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (row[index] is not string label) continue;
                if (!keys.TryGetValue(label, out var key)) keys.Add(label, key = Guid.NewGuid().ToString("D"));
                row[index] = key;
            }
        }
        return report with { Rows = rows };
    }

    protected override async Task<IReadOnlyDictionary<Guid, string>?> NamesAsync(string dimension, IReadOnlyCollection<Guid> ids,
        CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return dimension switch
        {
            FormKey => await FormNamesAsync(tenantId, ids, ct),
            CompanyKey => await context.Companies.AsNoTracking()
                .Where(company => company.TenantId == tenantId && ids.Contains(company.Id))
                .ToDictionaryAsync(company => company.Id, company => company.Name, ct),
            RespondentKey => await RespondentNamesAsync(ids, ct),
            _ => await ChoiceNamesAsync(dimension, tenantId, ids, ct),
        };
    }

    protected override string? EmptyLabel(string dimension) => dimension == RespondentKey
        ? FormsTexts.ResourceManager.GetString("RecordExport.Respondent.Unknown", CultureInfo.CurrentUICulture)
        : null;

    protected override string? TextLabel(string dimension, string value) => dimension switch
    {
        ChannelKey => FormsTexts.ResourceManager.GetString("RecordExport.Channel." + value, CultureInfo.CurrentUICulture),
        "state" => FormsTexts.ResourceManager.GetString("RecordExport.State." + value, CultureInfo.CurrentUICulture),
        _ => null,
    };

    protected override async Task<IReadOnlyList<Guid>> SubjectsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) =>
        await TenantRecords().Where(record => record.RespondentUserId.HasValue && ids.Contains(record.RespondentUserId.Value))
            .Select(record => record.RespondentUserId!.Value).Distinct().ToListAsync(cancellationToken);

    private async Task<Dictionary<Guid, string>> FormNamesAsync(Guid tenantId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var states = context.Set<FormDefinitionState>().AsNoTracking().Where(state => state.TenantId == tenantId
            && ids.Contains(state.DefinitionId));
        var versions = context.Set<FormVersion>().AsNoTracking().Where(version => version.TenantId == tenantId);
        return await (from state in states
                      join version in versions on state.ActiveVersionId equals (Guid?)version.Id
                      select new { state.DefinitionId, version.Name }).ToDictionaryAsync(row => row.DefinitionId, row => row.Name, ct);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> RespondentNamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var known = await TenantRecords()
            .Where(record => ids.Contains((record.RespondentUserId ?? record.RespondentContactId)!.Value))
            .Select(record => new { record.RespondentUserId, record.RespondentContactId }).Distinct().ToArrayAsync(ct);
        var userIds = known.Select(record => record.RespondentUserId).OfType<Guid>().ToArray();
        var contactIds = known.Select(record => record.RespondentContactId).OfType<Guid>().ToArray();
        var names = userIds.Length == 0
            ? new Dictionary<Guid, string>()
            : new Dictionary<Guid, string>(await accounts.FindLabelsAsync(userIds, ct));
        if (contactIds.Length > 0)
        {
            foreach (var (id, label) in await contacts.ListNamesByIdAsync(contactIds, ct)) names.TryAdd(id, label);
        }
        return names;
    }

    private async Task<IReadOnlyDictionary<Guid, string>?> ChoiceNamesAsync(string dimension, Guid tenantId,
        IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (_namedRecords is null || _resolved?.Fields.SingleOrDefault(field => field.Key == dimension) is not
            { Kind: FormSubmissionReportFields.FieldKind.Choice } field)
            return null;

        var fieldId = field.Question.FieldId;
        var values = FormRecordQueryFilters.Values(context, tenantId)
            .Where(value => value.FieldId == fieldId && value.ChoiceId.HasValue && ids.Contains(value.ChoiceId.Value));
        var labels = await (from value in values
                            join record in _namedRecords on value.RecordId equals record.Id
                            group new { value.ChoiceLabel, record.SubmittedAtUtc, record.Id } by value.ChoiceId!.Value into groupByChoice
                            select new
                            {
                                Choice = groupByChoice.Key,
                                Label = groupByChoice.OrderByDescending(value => value.SubmittedAtUtc).ThenByDescending(value => value.Id)
                                    .Select(value => value.ChoiceLabel).FirstOrDefault(),
                            }).ToListAsync(ct);
        return labels.Where(row => !string.IsNullOrEmpty(row.Label)).ToDictionary(row => row.Choice, row => row.Label!);
    }
}
