namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>La marca vigente junto con las revisiones disponibles para el editor autorizado.</summary>
public sealed record OrganizationBrandRow(
    uint Version,
    OrganizationBrandColorsResponse Colors,
    string Font,
    IReadOnlyList<OrganizationBrandRevisionResponse> Revisions,
    Guid? SavedByUserId = null);

/// <summary>Datos vigentes de la marca para la sesión, sin historial ni identidad del autor.</summary>
public sealed record OrganizationBrandSummaryRow(uint Version, OrganizationBrandColorsResponse Colors, string Font)
{
    public BrandImageResponse? Logo { get; init; }

    public BrandImageResponse? Icon { get; init; }
}
