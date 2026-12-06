using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Capabilities;

/// <summary>
/// Los errores del motor de reportes (<c>Reports.Query.*</c>, ADR 0074, pilar 2). Todos menos <see cref="Timeout"/> son del
/// pedido: vuelven al modelo como un rechazo que puede corregir, con el campo de la consulta que falló.
/// </summary>
public static class ReportQueryErrors
{
    /// <summary>El dataset con esa versión no existe.</summary>
    public const string UnknownDatasetCode = "Reports.Query.UnknownDataset";
    public static readonly Error UnknownDataset = Error.Validation(UnknownDatasetCode, "That dataset does not exist.");

    /// <summary>Una dimensión, una métrica o un orden que el dataset no declara.</summary>
    public const string UnknownDimensionCode = "Reports.Query.UnknownDimension";

    /// <summary>Un operador, una agrupación o un orden que la dimensión no admite.</summary>
    public const string OperatorNotAllowedCode = "Reports.Query.OperatorNotAllowed";

    /// <summary>Un valor que no se puede leer con el tipo de su dimensión, o una parte de la consulta mal armada.</summary>
    public const string InvalidValueCode = "Reports.Query.InvalidValue";

    /// <summary>Un <c>sum</c>, <c>avg</c>, <c>min</c> o <c>max</c> de un monto sin agrupar ni filtrar por su moneda.</summary>
    public const string MixedCurrenciesCode = "Reports.Query.MixedCurrencies";

    /// <summary>Más filtros, agrupaciones, métricas, órdenes o valores de los que admite una consulta.</summary>
    public const string TooComplexCode = "Reports.Query.TooComplex";

    /// <summary>
    /// La consulta pasó el <c>statement_timeout</c> del alcance de solo lectura. No es un rechazo que el modelo corrija: corta
    /// el turno con un error que la persona entiende.
    /// </summary>
    public const string TimeoutCode = "Reports.Query.Timeout";
    public static readonly Error Timeout = Error.ServiceUnavailable(TimeoutCode, "The query took too long.");
}
