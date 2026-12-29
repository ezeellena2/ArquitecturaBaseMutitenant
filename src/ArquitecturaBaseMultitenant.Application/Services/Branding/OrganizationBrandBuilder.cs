using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Convierte selecciones ya validadas y vuelve a calcular los avisos desde los valores originales.</summary>
internal static class OrganizationBrandBuilder
{
    internal static BrandColorChoices Choices(OrganizationBrandColorsResponse colors) =>
        new(Color(colors.Primary), Color(colors.Menu), Color(colors.MenuAccent),
            Color(colors.TopBar), Color(colors.Header), Color(colors.AlternateRow));

    private static BrandColor? Color(string? value) => value is null ? null : BrandColor.Create(value).Value;

    internal static IReadOnlyList<BrandAdjustmentResponse> Adjustments(BrandColorChoices choices) =>
        BrandPaletteRule.Derive(choices).Adjustments
            .Select(a => new BrandAdjustmentResponse(a.Piece, a.Reason, a.Chosen.Value, a.Used.Value)).ToArray();

    internal static OrganizationBrandResponse Detail(Guid tenantId, OrganizationBrandRow? row)
    {
        var colors = row?.Colors ?? new OrganizationBrandColorsResponse(null, null, null, null, null, null);
        var latest = row?.Revisions is { Count: > 0 } revisions ? revisions[0] : null;
        return new OrganizationBrandResponse(tenantId, row?.Version ?? 0, colors, row?.Font ?? BrandFont.InterKey,
            Adjustments(Choices(colors)), latest?.SavedAtUtc, latest?.SavedBy, row?.Revisions ?? [])
        {
            SavedByUserId = row?.SavedByUserId,
        };
    }
}
