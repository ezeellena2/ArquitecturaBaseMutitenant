namespace ArquitecturaBaseMultitenant.Api.Contracts.Organization;

/// <summary>Entrada HTTP para actualizar los colores y la letra de la marca de la organización.</summary>
public sealed record UpdateOrganizationBrandHttpRequest(
    BrandColorsHttpInput? Colors,
    string? Font,
    uint? Version)
{
    public override string ToString() => nameof(UpdateOrganizationBrandHttpRequest);
}

public sealed record BrandColorsHttpInput(
    string? Primary,
    string? Menu,
    string? MenuAccent,
    string? TopBar,
    string? Header,
    string? AlternateRow);
