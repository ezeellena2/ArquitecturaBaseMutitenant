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
    /// Corre <paramref name="query"/> y devuelve como mucho <paramref name="maxRows"/> filas, con el total y si quedó cortado.
    /// Con <paramref name="wholeOnly"/> (una descarga, que es todo o nada), si el total pasa el tope no trae ninguna fila: vuelve
    /// cortado y vacío. Los errores del motor son <c>Reports.Query.*</c>.
    /// </summary>
    Task<Result<ReportResult>> RunAsync(ReportQuery query, int maxRows, bool wholeOnly, CancellationToken cancellationToken);
}
