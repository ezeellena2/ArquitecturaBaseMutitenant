using System.Globalization;

namespace ArquitecturaBaseMultitenant.Application.Common.Formatting;

/// <summary>Serializa versiones y números técnicos invariantes para URLs, frames y referencias.</summary>
public static class VersionWireFormatter
{
    public static string Format(uint version) => version.ToString(CultureInfo.InvariantCulture);
    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
    public static string FormatHex(int value) => value.ToString("X", CultureInfo.InvariantCulture);
    public static string FormatUtcInstant(DateTime utc) => utc.ToString("O", CultureInfo.InvariantCulture);
    public static string FormatCanonicalDecimal(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
    /// <summary>Un decimal exacto con punto, sin notación científica ni ceros fraccionarios de más.</summary>
    public static string FormatPlainDecimal(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
    /// <summary>Un día civil ISO (<c>yyyy-MM-dd</c>), como va en el nombre de un archivo descargado; no es texto para leer.</summary>
    public static string FormatIsoDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
