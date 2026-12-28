using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

/// <summary>La consulta base de un dataset, sin su tipo de fila: lo que busca <see cref="SemanticReportExecutor"/> por la clave.</summary>
internal interface IReportDatasetQuery
{
    /// <summary>La clave con versión del dataset que resuelve, como <c>members@1</c> (<see cref="ReportDatasetDefinition.Id"/>).</summary>
    string DatasetId { get; }

    Task<Result<ReportDatasetDefinition>> ResolveAsync(ReportDatasetDefinition definition, ReportQuery query, CancellationToken cancellationToken);

    Task<Result<ReportResult>> RunAsync(ReportPlan plan, CancellationToken cancellationToken);
}

/// <summary>
/// La consulta base de un dataset de reporte (ADR 0074, pilar 2), junto a los readers de su área: una fila por cosa contada,
/// sin seguimiento y sobre el filtro EF y el RLS de siempre, y la expresión de cada dimensión y de cada valor que mide una
/// métrica. Nunca arma SQL en texto: el filtro, la agrupación, las métricas, el orden y el tope los arma
/// <see cref="SemanticReportExecutor"/> sobre estas expresiones.
/// </summary>
/// <remarks>
/// Los tipos que entiende el motor: una fecha es un <see cref="DateTime"/> UTC (o anulable); un uuid, un <see cref="Guid"/>; un
/// bool, un <see cref="bool"/>; un enum, un enum de C# o su texto; un texto y una moneda, un <see cref="string"/>; y lo que mide
/// un <c>sum</c>, <c>avg</c>, <c>min</c> o <c>max</c>, un número.
/// </remarks>
internal abstract class ReportDatasetQuery<TRow> : IReportDatasetQuery where TRow : class
{
    public abstract string DatasetId { get; }

    /// <summary>Las filas del dataset en la organización actual, con <c>AsNoTracking()</c>.</summary>
    protected abstract IQueryable<TRow> Query();

    /// <summary>La expresión de cada dimensión y de cada valor que mide una métrica, por su clave en la definición.</summary>
    protected abstract IReadOnlyDictionary<string, LambdaExpression> Fields { get; }

    /// <summary>Resuelve únicamente campos tipados de la consulta actual, dentro del alcance autorizado de solo lectura.</summary>
    protected virtual Task<Result<ReportDatasetDefinition>> ResolveAsync(ReportDatasetDefinition definition, ReportQuery query,
        CancellationToken cancellationToken) => Task.FromResult(Result.Success(definition));

    /// <summary>Prepara filas y expresiones después de validar la consulta con su definición concreta.</summary>
    protected virtual Task<Result<ReportQuerySource<TRow>>> PrepareAsync(ReportPlan plan, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(new ReportQuerySource<TRow>(Query(), Fields)));

    /// <summary>Declara un campo con su tipo, para escribir <see cref="Fields"/> sin perderlo.</summary>
    protected static LambdaExpression Field<TValue>(Expression<Func<TRow, TValue>> field) => field;

    /// <summary>
    /// El nombre de cada uuid de <paramref name="dimension"/> que se puede mostrar a una persona (el equipo, el rol, la empresa o
    /// la persona), en la cultura del pedido; <c>null</c> si esa dimensión no nombra nada. Un id sin nombre queda vacío.
    /// </summary>
    protected virtual Task<IReadOnlyDictionary<Guid, string>?> NamesAsync(string dimension, IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) => Task.FromResult<IReadOnlyDictionary<Guid, string>?>(null);

    /// <summary>El texto para una identidad ausente de esta dimensión, cuando el reporte lo está leyendo una persona.</summary>
    protected virtual string? EmptyLabel(string dimension) => null;

    /// <summary>La etiqueta de un valor de texto que tiene un nombre para la persona que lee el reporte.</summary>
    protected virtual string? TextLabel(string dimension, string value) => null;

    /// <summary>Separa las cuentas de las otras identidades cuando la dimensión de personas contiene ambas.</summary>
    protected virtual Task<IReadOnlyList<Guid>> SubjectsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken) => Task.FromResult(ids);

    /// <summary>Conserva la consulta base filtrada para resolver etiquetas de la misma selección cuando lee una persona.</summary>
    protected virtual void OnRowsFiltered(IQueryable<TRow> rows) { }

    /// <summary>Adapta los valores agrupados que salen en una consulta sin nombres.</summary>
    protected virtual ReportResult Mask(ReportPlan plan, ReportResult report) => report;

    Task<Result<ReportDatasetDefinition>> IReportDatasetQuery.ResolveAsync(ReportDatasetDefinition definition, ReportQuery query,
        CancellationToken cancellationToken) => ResolveAsync(definition, query, cancellationToken);

    async Task<Result<ReportResult>> IReportDatasetQuery.RunAsync(ReportPlan plan, CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(plan, cancellationToken);
        if (prepared.IsFailure) return prepared.Error;
        var result = await SemanticReportExecutor.RunAsync(prepared.Value, plan, OnRowsFiltered, cancellationToken);
        if (result.IsFailure) return result.Error;
        var value = result.Value;
        if (value.SubjectUserIds.Count > 0)
            value = value with { SubjectUserIds = await SubjectsAsync(value.SubjectUserIds, cancellationToken) };
        return plan.Named ? await NameAsync(plan, value, cancellationToken) : Mask(plan, value);
    }

    // Las columnas agrupadas van primero, en el orden de groupBy: cada uuid que nombra algo se cambia por su nombre.
    private async Task<ReportResult> NameAsync(ReportPlan plan, ReportResult result, CancellationToken ct)
    {
        var rows = result.Rows.Select(row => row.ToArray()).ToArray();
        for (var index = 0; index < plan.Query.GroupBy.Count; index++)
        {
            var dimension = plan.Query.GroupBy[index].Dimension;
            var ids = rows.Select(row => row[index]).OfType<Guid>().Distinct().ToArray();
            var names = ids.Length == 0 ? null : await NamesAsync(dimension, ids, ct);
            var empty = EmptyLabel(dimension);
            foreach (var row in rows)
            {
                if (row[index] is Guid id && names is not null) row[index] = names.GetValueOrDefault(id) ?? empty;
                if (row[index] is string text) row[index] = TextLabel(dimension, text) ?? text;
                if (row[index] is null) row[index] = empty;
            }
        }
        return result with { Rows = [.. rows.Select(row => (IReadOnlyList<object?>)row)] };
    }
}

/// <summary>
/// Consulta tipada de una invocación. El área puede aplicar sus filtros compartidos sobre las filas base. La expansión, que pasa
/// un valor múltiple a una fila por pertenencia, se usa exclusivamente al agrupar, tras filtrar las filas base.
/// </summary>
internal sealed record ReportQuerySource<TRow>(IQueryable<TRow> Rows, IReadOnlyDictionary<string, LambdaExpression> Fields,
    IReadOnlySet<string>? AppliedDimensions = null, Func<IQueryable<TRow>, IQueryable<TRow>>? ExpandGroups = null,
    IReadOnlyDictionary<string, string>? ColumnLabels = null);

/// <summary>
/// Una consulta ya validada contra su dataset, con la zona de la organización y el tope de filas; con <paramref name="WholeOnly"/>,
/// pasar el tope no trae ninguna fila, con <paramref name="Named"/> cada uuid agrupado vuelve con su nombre (<see cref="ReportRun"/>)
/// y con <paramref name="PermittedCompanyIds"/> las filas se restringen a las empresas donde quien consulta tiene permiso.
/// </summary>
internal sealed record ReportPlan(ReportDatasetDefinition Dataset, ReportQuery Query, string TimeZoneId, int MaxRows,
    Func<DateOnly, (DateTime StartUtc, DateTime EndUtc)> DayRangeUtc, bool WholeOnly = false, bool Named = false,
    IReadOnlyDictionary<string, int>? CurrencyMinorUnits = null, IReadOnlySet<Guid>? PermittedCompanyIds = null);
