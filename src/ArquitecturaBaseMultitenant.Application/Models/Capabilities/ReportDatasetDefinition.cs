using System.Resources;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Un dataset de reporte declarado por su área (ADR 0074, pilar 2). Es un dato: qué se puede filtrar, agrupar, medir y ordenar,
/// con qué permiso y en qué módulo. La consulta base vive en Infrastructure. Cambiar sus dimensiones o métricas es una versión
/// nueva: el reporte guardado lleva la suya.
/// </summary>
public sealed record ReportDatasetDefinition
{
    /// <summary>La clave sin versión, como <c>members</c>.</summary>
    public required string Key { get; init; }

    public required int Version { get; init; }

    public required Access Access { get; init; }

    /// <summary>Los permisos que pide, todos a la vez, los mismos que la pantalla que lista esos datos.</summary>
    public required IReadOnlyList<string> Permissions { get; init; }

    /// <summary>La clave del módulo que lo prende, o <c>null</c> en el núcleo.</summary>
    public string? Module { get; init; }

    /// <summary>La dimensión que da la empresa para medir los permisos en ella, o <c>null</c> si el dataset no es por empresa.</summary>
    public string? CompanyDimension { get; init; }

    public required IReadOnlyList<ReportDimension> Dimensions { get; init; }

    public required IReadOnlyList<ReportMetric> Metrics { get; init; }

    /// <summary>Familias cerradas de claves que la consulta concreta resuelve después de autorizar el dataset.</summary>
    public ReportDynamicFields? DynamicFields { get; init; }

    /// <summary>El permiso del área que se suma a los de lectura al descargar el reporte generado.</summary>
    public string? ExportPermission { get; init; }

    /// <summary>Los números de precisión decimal se entregan como texto canónico a los clientes JSON.</summary>
    public bool CanonicalNumericValues { get; init; }

    /// <summary>La dimensión que proyecta personas, de la que salen los <see cref="ReportResult.SubjectUserIds"/>.</summary>
    public string? SubjectDimension { get; init; }

    /// <summary>Por qué canales se ofrece y se ejecuta este dataset.</summary>
    public required CapabilityExposure Exposure { get; init; }

    /// <summary>Las rutas HTTP que muestran los mismos datos en la aplicación.</summary>
    public required IReadOnlyList<string> Routes { get; init; }

    /// <summary>La clave de la pantalla donde se ven estos datos, o <c>null</c> explícito si no tiene pantalla.</summary>
    public required CapabilityScreen? Screen { get; init; }

    /// <summary>La clave con versión, como <c>members@1</c>: sella el reporte guardado y arma sus textos.</summary>
    [JsonIgnore]
    public string Id => $"{Key}@{Version}";

    /// <summary>
    /// La lectura con que <c>CapabilityInvoker</c> autoriza el dataset: su acceso, sus permisos y su módulo, sin parámetros
    /// (la consulta la valida <c>ReportQueryPolicy</c>). Igual para el Asistente, la descarga y el MCP.
    /// </summary>
    public ReadCapability ToCapability(bool export = false) => new(Key, Version, Access,
        export && ExportPermission is { } permission ? [.. Permissions, permission] : Permissions, Module, [])
    {
        Exposure = Exposure,
        Routes = Routes,
        Screen = Screen,
    };

    /// <summary>
    /// De dónde salen su nombre y sus columnas (<c>Report.&lt;dataset&gt;@&lt;versión&gt;.Name</c> y <c>.Column.&lt;key&gt;</c>, en es y en):
    /// los del núcleo, de <see cref="ReportTexts"/>; los de un módulo, de los recursos del módulo, que se van con él (KAN-218).
    /// </summary>
    [JsonIgnore]
    public ResourceManager Texts { get; init; } = ReportTexts.ResourceManager;
}

/// <summary>Patrones anclados de las claves variables que admite el dataset. El esquema concreto se valida al ejecutar.</summary>
public sealed record ReportDynamicFields(string DimensionPattern, string MetricPattern);

/// <summary>Una dimensión de un dataset: por qué se puede filtrar, agrupar u ordenar.</summary>
/// <param name="Key">La clave de la dimensión en el dataset.</param>
/// <param name="Type">Su tipo, que dice cómo se leen los valores de un filtro.</param>
/// <param name="FilterOperators">Los operadores que admite como filtro; vacío si no se filtra por ella.</param>
/// <param name="Groupable">Si se puede agrupar por ella.</param>
/// <param name="Sortable">Si se puede ordenar por ella.</param>
public sealed record ReportDimension(string Key, ReportDimensionType Type, IReadOnlyList<ReportFilterOperator> FilterOperators,
    bool Groupable, bool Sortable)
{
    /// <summary>Una dimensión de valores sueltos (enum, uuid, texto o moneda): igual, distinto o en la lista; se agrupa y se ordena.</summary>
    public static ReportDimension Choice(string key, ReportDimensionType type) =>
        new(key, type, [ReportFilterOperator.Eq, ReportFilterOperator.Neq, ReportFilterOperator.In], Groupable: true, Sortable: true);

    /// <summary>Un sí o no: igual; se agrupa y se ordena.</summary>
    public static ReportDimension YesNo(string key) =>
        new(key, ReportDimensionType.Bool, [ReportFilterOperator.Eq], Groupable: true, Sortable: true);

    /// <summary>Un instante UTC: por día civil de la organización, igual, entre, antes o después; se agrupa por día, semana o mes.</summary>
    public static ReportDimension Instant(string key) => new(key, ReportDimensionType.Date,
        [ReportFilterOperator.Eq, ReportFilterOperator.Between, ReportFilterOperator.Gt, ReportFilterOperator.Gte,
            ReportFilterOperator.Lt, ReportFilterOperator.Lte], Groupable: true, Sortable: true);
}

/// <summary>El tipo de una dimensión.</summary>
public enum ReportDimensionType
{
    [JsonStringEnumMemberName("text")] Text,
    [JsonStringEnumMemberName("enum")] Enum,
    /// <summary>Un instante UTC: se filtra y se agrupa por día, semana o mes en la zona de la organización.</summary>
    [JsonStringEnumMemberName("date")] Date,
    [JsonStringEnumMemberName("uuid")] Uuid,
    [JsonStringEnumMemberName("bool")] Bool,
    /// <summary>La moneda ISO de un monto.</summary>
    [JsonStringEnumMemberName("currency")] Currency,
    /// <summary>Un número decimal recibido como texto canónico.</summary>
    [JsonStringEnumMemberName("number")] Number,
    /// <summary>Una fecha civil ya almacenada, que no se convierte de zona horaria.</summary>
    [JsonStringEnumMemberName("civilDate")] CivilDate,
}

/// <summary>Los operadores de un filtro, lista cerrada.</summary>
public enum ReportFilterOperator
{
    [JsonStringEnumMemberName("eq")] Eq,
    [JsonStringEnumMemberName("neq")] Neq,
    [JsonStringEnumMemberName("in")] In,
    [JsonStringEnumMemberName("between")] Between,
    [JsonStringEnumMemberName("gt")] Gt,
    [JsonStringEnumMemberName("gte")] Gte,
    [JsonStringEnumMemberName("lt")] Lt,
    [JsonStringEnumMemberName("lte")] Lte,
    /// <summary>Contiene el texto, sin distinguir acentos ni mayúsculas.</summary>
    [JsonStringEnumMemberName("contains")] Contains,
}

/// <summary>Una métrica de un dataset.</summary>
/// <param name="Key">La clave de la métrica en el dataset.</param>
/// <param name="Kind">Qué calcula.</param>
/// <param name="Of">La dimensión o el valor que mide; <c>null</c> en <c>count</c>.</param>
/// <param name="Money">
/// La dimensión de moneda del monto que mide, si mide dinero: un <c>sum</c>, <c>avg</c>, <c>min</c> o <c>max</c> exige agrupar o
/// filtrar por ella (<c>Reports.Query.MixedCurrencies</c>).
/// </param>
public sealed record ReportMetric(string Key, ReportMetricKind Kind, string? Of = null, string? Money = null);

/// <summary>La clase de una métrica.</summary>
public enum ReportMetricKind
{
    [JsonStringEnumMemberName("count")] Count,
    [JsonStringEnumMemberName("count_distinct")] CountDistinct,
    [JsonStringEnumMemberName("sum")] Sum,
    [JsonStringEnumMemberName("avg")] Avg,
    [JsonStringEnumMemberName("min")] Min,
    [JsonStringEnumMemberName("max")] Max,
}
