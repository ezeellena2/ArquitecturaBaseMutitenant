using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Consulta del tablero de respuestas agrupado por día, semana o mes en la zona horaria de quien consulta (E15).</summary>
public sealed record FormDashboardHttpRequest(
    FormRecordFiltersHttpRequest? Filters,
    FormDashboardPeriod? Period)
{
    public override string ToString() => nameof(FormDashboardHttpRequest);
}
