namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>Los colores que eligió la organización, cada uno en <c>#RRGGBB</c>. <c>null</c> es «Automático»: lo calcula la regla.</summary>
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
    // El Asistente necesita saber qué cuenta olvidar, pero el identificador no sale por HTTP.
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? SavedByUserId { get; init; }

    public OrganizationBrandImageResponse Logo { get; init; } = OrganizationBrandImageResponse.Empty;

    public OrganizationBrandImageResponse Icon { get; init; } = OrganizationBrandImageResponse.Empty;

    public const int MaxRevisions = 10;
    public const int MaxAdjustments = 8;
}

public sealed record UpdateOrganizationBrandResponse(
    uint Version,
    IReadOnlyList<BrandAdjustmentResponse> Adjustments);

public sealed record OrganizationBrandSummary(
    uint Version,
    OrganizationBrandColorsResponse Colors,
    string Font)
{
    public BrandImageResponse? Logo { get; init; }

    public BrandImageResponse? Icon { get; init; }
}
