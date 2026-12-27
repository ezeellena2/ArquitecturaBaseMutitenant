using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>Cómo corre una consulta de reporte.</summary>
/// <param name="MaxRows">Las filas que trae como mucho.</param>
/// <param name="WholeOnly">Todo o nada (una descarga): si el total pasa el tope, no trae ninguna fila y vuelve cortado y vacío.</param>
/// <param name="Named">
/// Para una persona (la tarjeta y la planilla), nunca para el modelo: cada dimensión uuid agrupada vuelve con el nombre de lo
/// que identifica (el equipo, el rol, la empresa o la persona), o vacía si ya no tiene.
/// </param>
public sealed record ReportRun(int MaxRows, bool WholeOnly = false, bool Named = false)
{
    /// <summary>
    /// Empresas activas donde quien consulta tiene los permisos de empresa del dataset, o <c>null</c> si el permiso vale en toda
    /// la organización o el dataset no exige permisos de empresa. Un conjunto vacío impide sumar filas de cualquier empresa.
    /// </summary>
    public IReadOnlySet<Guid>? PermittedCompanyIds { get; init; }
}

/// <summary>
/// El resultado de un reporte, calculado en la base con los permisos de ese momento: sus columnas, las filas hasta el tope
/// pedido, el total y si quedó cortado. <see cref="SubjectUserIds"/> son las personas que proyecta la dimensión sujeto.
/// </summary>
public sealed record ReportResult(IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int TotalRows,
    bool Truncated, IReadOnlyList<Guid> SubjectUserIds)
{
    /// <summary>Los clientes JSON pueden leer el decimal exacto. El Excel sigue usando los valores tipados de <see cref="Rows"/>.</summary>
    public IReadOnlyList<IReadOnlyList<object?>> RowsForJson(ReportDatasetDefinition dataset) => !dataset.CanonicalNumericValues ? Rows
        : [.. Rows.Select(row => (IReadOnlyList<object?>)[.. row.Select(value =>
            value is decimal number ? VersionWireFormatter.FormatPlainDecimal(number) : value)])];
}

/// <summary>Una columna: una dimensión agrupada o una métrica, con la clave de su texto (<c>Report.&lt;dataset&gt;@&lt;v&gt;.Column.&lt;key&gt;</c>).</summary>
public sealed record ReportColumn(string Key, ReportColumnType Type, string LabelKey,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Label = null)
{
    /// <summary>La planilla conserva la precisión del monto sin alterar el valor numérico del contrato.</summary>
    [JsonIgnore]
    public bool IsMonetary { get; init; }
}

/// <summary>El tipo de una columna: el de su dimensión, o un número si es una métrica.</summary>
public enum ReportColumnType
{
    [JsonStringEnumMemberName("text")] Text,
    [JsonStringEnumMemberName("enum")] Enum,
    [JsonStringEnumMemberName("date")] Date,
    [JsonStringEnumMemberName("uuid")] Uuid,
    [JsonStringEnumMemberName("bool")] Bool,
    [JsonStringEnumMemberName("currency")] Currency,
    [JsonStringEnumMemberName("number")] Number,
}
