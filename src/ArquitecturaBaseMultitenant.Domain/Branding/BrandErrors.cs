using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Errores de validación de colores y letras en la marca de una organización.</summary>
public static class BrandErrors
{
    public const string ColorInvalidCode = "Branding.Brand.ColorInvalid";
    public const string FontUnknownCode = "Branding.Brand.FontUnknown";

    public static readonly Error ColorInvalid = Error.Validation(ColorInvalidCode, "The color code must be a valid #RRGGBB value.");
    public static readonly Error FontUnknown = Error.Validation(FontUnknownCode, "The font is not on the supported list.");
}
