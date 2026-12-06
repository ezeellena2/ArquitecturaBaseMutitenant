using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Capabilities;

/// <summary>Los errores del motor de reportes (<c>Reports.Query.*</c>, ADR 0074, pilar 2).</summary>
public static class ReportQueryErrors
{
    /// <summary>
    /// La consulta pasó el <c>statement_timeout</c> del alcance de solo lectura. No es un rechazo que el modelo corrija: corta
    /// el turno con un error que la persona entiende.
    /// </summary>
    public const string TimeoutCode = "Reports.Query.Timeout";
    public static readonly Error Timeout = Error.ServiceUnavailable(TimeoutCode, "The query took too long.");
}
