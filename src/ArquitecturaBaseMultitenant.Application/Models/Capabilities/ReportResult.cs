using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// El resultado de un reporte, calculado en la base con los permisos de ese momento: sus columnas, las filas hasta el tope
/// pedido, el total y si quedó cortado. <see cref="SubjectUserIds"/> son las personas que proyecta la dimensión sujeto.
/// </summary>
public sealed record ReportResult(IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int TotalRows,
    bool Truncated, IReadOnlyList<Guid> SubjectUserIds);

/// <summary>Una columna: una dimensión agrupada o una métrica, con la clave de su texto (<c>Report.&lt;dataset&gt;@&lt;v&gt;.Column.&lt;key&gt;</c>).</summary>
public sealed record ReportColumn(string Key, ReportColumnType Type, string LabelKey);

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
