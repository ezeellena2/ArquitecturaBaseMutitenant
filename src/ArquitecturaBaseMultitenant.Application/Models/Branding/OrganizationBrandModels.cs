namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>Modelos de salida del contrato HTTP de la marca de una organización y su resumen en /api/me.</summary>
public sealed record OrganizationBrandColorsResponse(
    string? Primary,
    string? Menu,
    string? MenuAccent,
    string? TopBar,
    string? Header,
    string? AlternateRow);

public sealed record BrandAdjustmentResponse(
    string Piece,
    string Reason,
    string Chosen,
    string Used);

public sealed record OrganizationBrandRevisionResponse(
    int Number,
    OrganizationBrandColorsResponse Colors,
    string Font,
    DateTime SavedAtUtc,
    string SavedBy);

public sealed record OrganizationBrandResponse(
    Guid Id,
    uint Version,
    OrganizationBrandColorsResponse Colors,
    string Font,
    IReadOnlyList<BrandAdjustmentResponse> Adjustments,
    DateTime? SavedAtUtc,
    string? SavedBy,
    IReadOnlyList<OrganizationBrandRevisionResponse> Revisions)
{
    public const int MaxRevisions = 10;
    public const int MaxAdjustments = 8;
}

public sealed record UpdateOrganizationBrandResponse(
    uint Version,
    IReadOnlyList<BrandAdjustmentResponse> Adjustments);

public sealed record OrganizationBrandSummary(
    uint Version,
    OrganizationBrandColorsResponse Colors,
    string Font);
