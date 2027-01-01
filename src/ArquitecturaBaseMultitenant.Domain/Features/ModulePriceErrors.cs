using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Rechazos de una publicación del catálogo de precios de Plataforma.</summary>
public static class ModulePriceErrors
{
    public const string InvalidCode = "Features.Price.Invalid";
    public const string DuplicateCode = "Features.Price.Duplicate";

    public static readonly Error Invalid = Error.Validation(InvalidCode, "Invalid price, limits or effective date.");
    public static readonly Error Duplicate = Error.Conflict(DuplicateCode, "A price already starts on that date.");
}
