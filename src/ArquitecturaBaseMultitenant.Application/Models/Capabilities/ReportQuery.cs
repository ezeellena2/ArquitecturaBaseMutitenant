using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// La consulta estructurada de un reporte: lo que pide el modelo y lo que guarda el reporte del mensaje, nunca filas ni nombres.
/// La valida <c>ReportQueryValidator</c> contra la definición de su dataset, con los topes de <see cref="ReportQueryLimits"/>.
/// </summary>
public sealed record ReportQuery(string Dataset, int Version, IReadOnlyList<ReportFilter> Filters, IReadOnlyList<ReportGrouping> GroupBy,
    IReadOnlyList<ReportMetricSelection> Metrics, IReadOnlyList<ReportSort> Sort);

/// <summary>
/// Un filtro sobre una dimensión: <see cref="Value"/> para un operador de un valor, <see cref="Values"/> para <c>in</c> y
/// <see cref="From"/> y <see cref="To"/> para <c>between</c>. Los valores van como texto y se leen según el tipo de la dimensión.
/// </summary>
public sealed record ReportFilter(string Dimension, ReportFilterOperator Op, string? Value = null, IReadOnlyList<string>? Values = null,
    string? From = null, string? To = null);

/// <summary>Una agrupación; <see cref="Bucket"/> solo en una dimensión de fecha.</summary>
public sealed record ReportGrouping(string Dimension, ReportDateBucket? Bucket = null);

/// <summary>El tramo de una agrupación por fecha, en la zona de la organización.</summary>
public enum ReportDateBucket
{
    [JsonStringEnumMemberName("day")] Day,
    [JsonStringEnumMemberName("week")] Week,
    [JsonStringEnumMemberName("month")] Month,
}

/// <summary>Una métrica pedida, por su clave en el dataset.</summary>
public sealed record ReportMetricSelection(string Key);

/// <summary>Un orden, por una dimensión agrupada o una métrica pedida.</summary>
public sealed record ReportSort(string Key, bool Desc = false);

/// <summary>Los topes de una consulta: más es <c>Reports.Query.TooComplex</c>.</summary>
public static class ReportQueryLimits
{
    public const int MaxFilters = 8;
    public const int MaxGroupBy = 3;
    public const int MaxMetrics = 5;
    public const int MaxSort = 3;

    /// <summary>Una clave de columna, incluida la subcolumna sellada de una dimensión.</summary>
    public const int MaxKeyLength = 96;

    /// <summary>Los valores de un filtro <c>in</c>.</summary>
    public const int MaxFilterValues = 50;

    /// <summary>El largo de un valor de texto de un filtro.</summary>
    public const int MaxValueLength = 200;
}

/// <summary>Una consulta con la definición de su dataset, lo que valida <c>ReportQueryValidator</c>.</summary>
public sealed record ReportQueryCheck(ReportQuery Query, ReportDatasetDefinition Dataset);
