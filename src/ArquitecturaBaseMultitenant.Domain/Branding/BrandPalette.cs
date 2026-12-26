using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Colores elegidos por una organización antes de derivar la paleta; lo nulo queda en automático.</summary>
public sealed record BrandColorChoices(
    BrandColor? Primary = null,
    BrandColor? Menu = null,
    BrandColor? MenuAccent = null,
    BrandColor? TopBar = null,
    BrandColor? Header = null,
    BrandColor? AlternateRow = null)
{
    public static BrandColorChoices Empty { get; } = new();

    public bool IsEmpty =>
        Primary is null
        && Menu is null
        && MenuAccent is null
        && TopBar is null
        && Header is null
        && AlternateRow is null;
}

/// <summary>Paleta derivada por la regla de marca con sus tokens CSS en #RRGGBB y los avisos de ajuste aplicados.</summary>
public sealed class BrandPalette
{
    public BrandPalette(
        IReadOnlyDictionary<string, BrandColor> tokens,
        IReadOnlyList<BrandAdjustment> adjustments)
    {
        Tokens = tokens;
        Adjustments = adjustments;
    }

    public static BrandPalette Empty { get; } = new(
        new Dictionary<string, BrandColor>(StringComparer.Ordinal),
        []);

    public IReadOnlyDictionary<string, BrandColor> Tokens { get; }

    public IReadOnlyList<BrandAdjustment> Adjustments { get; }

    public bool IsDefault => Tokens.Count == 0;

    public bool HasColoredTopBar => Tokens.ContainsKey("--cabecera-fondo");

    public bool UnderlinesLinks => Adjustments.Any(adjustment =>
        adjustment.Reason == BrandAdjustmentReasons.LinksUnderlined);
}
