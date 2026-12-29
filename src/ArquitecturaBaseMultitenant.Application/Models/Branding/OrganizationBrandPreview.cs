namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>Comparación de colores y letra sin modificar la versión de la marca ni presentarla como guardada.</summary>
public sealed record OrganizationBrandPreview(
    Guid Id,
    uint Version,
    OrganizationBrandSummary Before,
    OrganizationBrandColorsResponse Colors,
    string Font,
    IReadOnlyList<BrandAdjustmentResponse> Adjustments,
    string Link);
