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
            ReportDimensionType.Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var day) && day > DateOnly.MinValue && day < DateOnly.MaxValue ? day : null,
            ReportDimensionType.Uuid => Guid.TryParse(value, out var id) && id != Guid.Empty ? id : null,
            ReportDimensionType.Bool => bool.TryParse(value, out var flag) ? flag : null,
            ReportDimensionType.Currency => value.Length == 3 && value.All(char.IsAsciiLetterUpper) ? value : null,
            ReportDimensionType.Enum => value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') ? value : null,
            _ => value,
        };
    }

    /// <summary>Si el operador tiene sentido con el tipo: <c>contains</c> solo en un texto y los rangos solo en una fecha.</summary>
    public static bool Fits(ReportDimensionType type, ReportFilterOperator op) => op switch
    {
        ReportFilterOperator.Contains => type == ReportDimensionType.Text,
        ReportFilterOperator.Between or ReportFilterOperator.Gt or ReportFilterOperator.Gte or ReportFilterOperator.Lt
            or ReportFilterOperator.Lte => type == ReportDimensionType.Date,
        _ => true,
    };
}
