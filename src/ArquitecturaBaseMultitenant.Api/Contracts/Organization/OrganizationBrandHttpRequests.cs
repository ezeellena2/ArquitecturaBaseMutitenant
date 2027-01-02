using ArquitecturaBaseMultitenant.Api.Json;
using ArquitecturaBaseMultitenant.Application.Models.Branding;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Organization;

/// <summary>Entrada HTTP para actualizar los colores y la letra de la marca de la organización.</summary>
public sealed record UpdateOrganizationBrandHttpRequest(
    BrandColorsHttpInput? Colors,
    string? Font,
    uint? Version)
{
    public override string ToString() => nameof(UpdateOrganizationBrandHttpRequest);
}

/// <summary>El archivo de la imagen y la versión que estaba viendo quien la sube.</summary>
public sealed class UploadBrandImageHttpRequest
{
    public IFormFile? File { get; init; }

    public uint? Version { get; init; }

    public override string ToString() => nameof(UploadBrandImageHttpRequest);
}

public sealed record RestoreBrandImageHttpRequest(uint? Version)
{
    public override string ToString() => nameof(RestoreBrandImageHttpRequest);
}

/// <summary>Los códigos deben llegar completos en <c>#RRGGBB</c> para que solo <c>null</c> signifique «Automático».
/// Una cadena vacía o con espacios no equivale a quitar el color.</summary>
public sealed record BrandColorsHttpInput(
    [property: RawText] string? Primary,
    [property: RawText] string? Menu,
    [property: RawText] string? MenuAccent,
    [property: RawText] string? TopBar,
    [property: RawText] string? Header,
    [property: RawText] string? AlternateRow);

/// <summary>Traslada las opciones originales, incluido el modo automático, sin validarlas en el contrato.</summary>
public static class OrganizationBrandHttpMappings
{
    public static UpdateOrganizationBrandRequest ToModel(this UpdateOrganizationBrandHttpRequest request) =>
        new(request.Colors is { } c
            ? new OrganizationBrandColorsResponse(c.Primary, c.Menu, c.MenuAccent, c.TopBar, c.Header, c.AlternateRow)
            : null, request.Font, request.Version);
}
