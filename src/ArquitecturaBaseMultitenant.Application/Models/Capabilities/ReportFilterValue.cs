using System.Globalization;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Cómo se lee el valor de un filtro según el tipo de su dimensión, igual en el validador y en el motor: una fecha es un día
/// civil (<c>yyyy-MM-dd</c>) en la zona de la organización; un uuid, un Guid no vacío; un bool, <c>true</c> o <c>false</c>; una
/// moneda, su código ISO en mayúsculas; un enum, su nombre; y un texto, cualquiera hasta <see cref="ReportQueryLimits.MaxValueLength"/>.
/// </summary>
public static class ReportFilterValue
{
    /// <summary>El valor leído (<see cref="DateOnly"/>, <see cref="Guid"/>, <see cref="bool"/> o texto), o <c>null</c> si no se puede leer.</summary>
    public static object? Read(ReportDimensionType type, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > ReportQueryLimits.MaxValueLength) return null;
        var value = raw.Trim();
        return type switch
        {
            ReportDimensionType.Date or ReportDimensionType.CivilDate => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var day) && day > DateOnly.MinValue && day < DateOnly.MaxValue ? day : null,
            ReportDimensionType.Uuid => Guid.TryParse(value, out var id) && id != Guid.Empty ? id : null,
            ReportDimensionType.Bool => bool.TryParse(value, out var flag) ? flag : null,
            ReportDimensionType.Currency => value.Length == 3 && value.All(char.IsAsciiLetterUpper) ? value : null,
            ReportDimensionType.Enum => value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') ? value : null,
            ReportDimensionType.Number => ReadDecimal(value),
            _ => value,
        };
    }

    /// <summary>Si el operador tiene sentido con el tipo: <c>contains</c> en texto y rangos en fechas y números.</summary>
    public static bool Fits(ReportDimensionType type, ReportFilterOperator op) => op switch
    {
        ReportFilterOperator.Contains => type == ReportDimensionType.Text,
        ReportFilterOperator.Between or ReportFilterOperator.Gt or ReportFilterOperator.Gte or ReportFilterOperator.Lt
            or ReportFilterOperator.Lte => IsDate(type) || type == ReportDimensionType.Number,
        _ => true,
    };

    internal static bool IsDate(ReportDimensionType type) => type is ReportDimensionType.Date or ReportDimensionType.CivilDate;

    private static decimal? ReadDecimal(string value)
    {
        var unsigned = value.TrimStart('-');
        var point = unsigned.IndexOf('.', StringComparison.Ordinal);
        if (unsigned.StartsWith('+') || point == 0 || unsigned.EndsWith('.')) return null;
        // Decimal redondea una entrada que no cabe. Se verifica primero la precisión y la escala sin ceros a la derecha.
        var canonical = point < 0 ? unsigned : unsigned.TrimEnd('0');
        var significant = canonical.Replace(".", string.Empty, StringComparison.Ordinal).TrimStart('0');
        if (significant.Length > 28 || (point >= 0 && canonical.Length - point - 1 > 28)) return null;
        return decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
