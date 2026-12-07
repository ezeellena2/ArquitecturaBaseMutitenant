using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

/// <summary>La consulta base de un dataset, sin su tipo de fila: lo que busca <see cref="SemanticReportExecutor"/> por la clave.</summary>
internal interface IReportDatasetQuery
{
    /// <summary>La clave con versión del dataset que resuelve, como <c>members@1</c> (<see cref="ReportDatasetDefinition.Id"/>).</summary>
    string DatasetId { get; }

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

    /// <summary>Declara un campo con su tipo, para escribir <see cref="Fields"/> sin perderlo.</summary>
    protected static LambdaExpression Field<TValue>(Expression<Func<TRow, TValue>> field) => field;

    Task<Result<ReportResult>> IReportDatasetQuery.RunAsync(ReportPlan plan, CancellationToken cancellationToken) =>
        SemanticReportExecutor.RunAsync(Query(), Fields, plan, cancellationToken);
}

/// <summary>
/// Una consulta ya validada contra su dataset, con la zona de la organización y el tope de filas; con <paramref name="WholeOnly"/>,
/// pasar el tope no trae ninguna fila.
/// </summary>
internal sealed record ReportPlan(ReportDatasetDefinition Dataset, ReportQuery Query, string TimeZoneId, int MaxRows,
    Func<DateOnly, (DateTime StartUtc, DateTime EndUtc)> DayRangeUtc, bool WholeOnly = false);
