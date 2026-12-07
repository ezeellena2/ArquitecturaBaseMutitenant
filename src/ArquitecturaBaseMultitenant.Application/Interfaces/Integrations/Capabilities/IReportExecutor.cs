using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// El motor de reportes (<c>SemanticReportExecutor</c>, en Infrastructure): valida la consulta contra su dataset y arma filtro,
/// agrupación, métricas, orden y tope sobre la consulta base del área, con árboles de expresión y nunca con SQL en texto.
/// Las fechas se agrupan en la zona de la organización; un monto exige agrupar o filtrar por su moneda.
/// </summary>
public interface IReportExecutor
{
    /// <summary>
    /// Corre <paramref name="query"/> como dice <paramref name="run"/>: como mucho <see cref="ReportRun.MaxRows"/> filas, con el
    /// total y si quedó cortado. Los errores del motor son <c>Reports.Query.*</c>.
    /// </summary>
    Task<Result<ReportResult>> RunAsync(ReportQuery query, ReportRun run, CancellationToken cancellationToken);
}
