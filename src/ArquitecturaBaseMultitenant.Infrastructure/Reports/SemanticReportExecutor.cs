using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

/// <summary>
/// El único motor de reportes (ADR 0074, pilar 2; ADR 0053): valida la consulta con <see cref="ReportQueryPolicy"/>, comprueba
/// que la empresa que nombra un filtro sea de la organización, y arma filtro, agrupación, métricas, orden y tope sobre la consulta
/// base del dataset con árboles de expresión que EF traduce, nunca con SQL en texto. Las fechas se filtran y agrupan por día,
/// semana (desde el lunes) o mes en la zona de la organización, como el tablero de la E15. Corre dentro del alcance de solo
/// lectura de quien lo llama, con su <c>statement_timeout</c>.
/// </summary>
internal sealed partial class SemanticReportExecutor(ReportQueryPolicy policy, IEnumerable<IReportDatasetQuery> queries,
    ApplicationDbContext context, ITenantSettingsReader settings, ITimeZoneService zones, ICurrencyCatalog currencies) : IReportExecutor
{
    public async Task<Result<ReportResult>> RunAsync(ReportQuery query, ReportRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(run.MaxRows);
        var catalog = policy.CheckShape(query);
        if (catalog.IsFailure) return catalog.Error;
        var definition = catalog.Value;
        var source = queries.SingleOrDefault(candidate => candidate.DatasetId == definition.Id
            || candidate is IReportDatasetSource source && source.Datasets.Any(dataset => dataset.Id == definition.Id))
            ?? throw new InvalidOperationException($"The dataset {definition.Id} has no registered base query.");
        var resolved = await source.ResolveAsync(definition, query, cancellationToken);
        if (resolved.IsFailure) return resolved.Error;
        var checkedQuery = ReportQueryPolicy.CheckResolved(query, resolved.Value);
        if (checkedQuery.IsFailure) return checkedQuery.Error;
        if (!await CompaniesAreOwnAsync(definition, query, run, cancellationToken)) return CompanyErrors.NotFound;

        var timeZoneId = (await settings.FindCurrentAsync(cancellationToken))?.DefaultTimeZoneId ?? TimeZoneInfo.Utc.Id;
        var hasMoney = checkedQuery.Value.Metrics.Any(metric => metric.Money is not null
            && query.Metrics.Any(selection => selection.Key == metric.Key));
        var minorUnits = hasMoney
            ? (await currencies.ListAsync(cancellationToken)).Where(entry => entry.MinorUnits.HasValue)
                .ToDictionary(entry => entry.Code, entry => entry.MinorUnits!.Value, StringComparer.Ordinal)
            : null;
        return await source.RunAsync(new ReportPlan(checkedQuery.Value, query, timeZoneId, run.MaxRows, day =>
        {
            var range = zones.GetDayRangeUtc(day, timeZoneId);
            return (range.StartUtc, range.EndUtc);
        }, run.WholeOnly, run.Named, minorUnits, run.PermittedCompanyIds), cancellationToken);
    }

    // La empresa que nombra un filtro (igual o en la lista) tiene que ser de la organización y estar dentro del alcance permitido.
    private async Task<bool> CompaniesAreOwnAsync(ReportDatasetDefinition dataset, ReportQuery query, ReportRun run, CancellationToken ct)
    {
        if (dataset.CompanyDimension is not { } company) return true;
        Guid[] ids = [.. query.Filters
            .Where(filter => filter.Dimension == company && filter.Op is ReportFilterOperator.Eq or ReportFilterOperator.In)
            .SelectMany(filter => filter.Op == ReportFilterOperator.In ? filter.Values! : [filter.Value!])
            .Select(value => (Guid)ReportFilterValue.Read(ReportDimensionType.Uuid, value)!)
            .Distinct()];
        if (ids.Length == 0) return true;
        if (run.PermittedCompanyIds is { } permitted && ids.Any(id => !permitted.Contains(id))) return false;
        return await context.Companies.AsNoTracking().CountAsync(item => ids.Contains(item.Id), ct) == ids.Length;
    }
}
