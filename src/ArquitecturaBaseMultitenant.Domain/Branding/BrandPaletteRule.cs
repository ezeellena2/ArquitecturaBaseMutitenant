using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Calcula los tokens CSS y avisos legibles de una marca con aritmética RGB entera y pasos de 1 %.</summary>
public static class BrandPaletteRule
{
    private const double TextMinContrast = 4.5;
    private const double GraphicMinContrast = 3.0;
    private const double LinkDistinctionContrast = 1.8;

    private static readonly BrandColor DefaultPrimary = BrandColor.FromRgb(0x00, 0x69, 0x5E);
    private static readonly BrandColor DefaultMenu = BrandColor.FromRgb(0x23, 0x2A, 0x32);
    private static readonly BrandColor DefaultMenuAccent = BrandColor.FromRgb(0xA3, 0xC9, 0xC5);
    private static readonly BrandColor DefaultHeader = BrandColor.FromRgb(0xED, 0xF2, 0xF9);
    private static readonly BrandColor DefaultAlternateRow = BrandColor.FromRgb(0xF9, 0xFB, 0xFE);

    private static readonly BrandColor White = BrandColor.FromRgb(0xFF, 0xFF, 0xFF);
    private static readonly BrandColor Black = BrandColor.FromRgb(0x00, 0x00, 0x00);
    private static readonly BrandColor Text1 = BrandColor.FromRgb(0x17, 0x25, 0x3A);
    private static readonly BrandColor Text2 = BrandColor.FromRgb(0x46, 0x55, 0x6C);
    private static readonly BrandColor Text3 = BrandColor.FromRgb(0x60, 0x6D, 0x81);
    private static readonly BrandColor Surface3 = BrandColor.FromRgb(0xE7, 0xED, 0xF6);
    private static readonly BrandColor CanvasBackground = BrandColor.FromRgb(0xF6, 0xF8, 0xFC);

    private static readonly BrandColor[] HeaderInks = [Text1, Text2];
    private static readonly BrandColor[] AlternateRowInks =
    [
        Text1,
        Text2,
        Text3,
        BrandColor.FromRgb(0x00, 0x65, 0x33),
        BrandColor.FromRgb(0x8E, 0x54, 0x00),
        BrandColor.FromRgb(0xD3, 0x2E, 0x34),
    ];

    public static BrandPalette Derive(BrandColorChoices choices)
    {
        if (choices.IsEmpty)
        {
            return BrandPalette.Empty;
        }

        var tokens = new Dictionary<string, BrandColor>(StringComparer.Ordinal);
        var adjustments = new List<BrandAdjustment>();
        var primarySource = choices.Primary ?? DefaultPrimary;
        var header = ResolveHeader(choices.Header);
        var alternateRow = ResolveAlternateRow(choices.AlternateRow);

        var brandColor = ApplyPrimary(choices, alternateRow, tokens, adjustments);
        ApplyMenu(choices, primarySource, brandColor, tokens, adjustments);
        ApplyTopBar(choices.TopBar, primarySource, tokens, adjustments);
        ApplyHeaderAndRows(choices, header, alternateRow, tokens, adjustments);
        tokens["--cab-acento"] = Readable(brandColor, [header]);

        return new BrandPalette(tokens, adjustments);
    }

    public static double RelativeLuminance(BrandColor color) =>
        0.2126 * ChannelLuminance(color.Red)
        + 0.7152 * ChannelLuminance(color.Green)
        + 0.0722 * ChannelLuminance(color.Blue);

    public static double ContrastRatio(BrandColor first, BrandColor second)
    {
        var firstLuminance = RelativeLuminance(first);
        var secondLuminance = RelativeLuminance(second);
        return (Math.Max(firstLuminance, secondLuminance) + 0.05)
            / (Math.Min(firstLuminance, secondLuminance) + 0.05);
    }

    public static BrandColor Mix(BrandColor from, BrandColor to, double amount) => BrandColor.FromRgb(
        MixChannel(from.Red, to.Red, amount),
        MixChannel(from.Green, to.Green, amount),
        MixChannel(from.Blue, to.Blue, amount));

    private static BrandColor ResolveHeader(BrandColor? chosenHeader) =>
        chosenHeader is null
            ? DefaultHeader
            : StepToward(chosenHeader, White, bg => AreAllReadable(HeaderInks, bg, TextMinContrast));

    private static BrandColor ResolveAlternateRow(BrandColor? chosenAlternateRow) =>
        chosenAlternateRow is null
            ? DefaultAlternateRow
            : StepToward(chosenAlternateRow, White, bg => AreAllReadable(AlternateRowInks, bg, TextMinContrast));

    private static BrandColor ApplyPrimary(
        BrandColorChoices choices,
        BrandColor alternateRow,
        Dictionary<string, BrandColor> tokens,
        List<BrandAdjustment> adjustments)
    {
        if (choices.Primary is not { } chosen)
        {
            return DefaultPrimary;
        }

        // De un color casi blanco no sale un tinte que se vea: sale de su tono oscuro.
        var tintBase = RelativeLuminance(chosen) >= 0.8 ? Readable(chosen, [White]) : chosen;
        var hover = Tint(tintBase, 0.9);
        var soft = Tint(tintBase, 0.85);
        var brandColor = Readable(chosen, [White, soft, hover, alternateRow, Surface3, CanvasBackground]);

        var darkText = ContrastRatio(White, chosen) < GraphicMinContrast;
        var button = darkText
            ? StepToward(chosen, White, candidate => ContrastRatio(candidate, Text1) >= TextMinContrast)
            : StepToward(chosen, Black, candidate => ContrastRatio(candidate, White) >= TextMinContrast);
        var veryLightButton = RelativeLuminance(button) > 0.8;
        var menuSource = choices.Menu ?? DefaultMenu;
        var coverFromMenu = darkText && ContrastRatio(White, menuSource) >= 9.0;
        var cover = coverFromMenu ? Mix(menuSource, Black, 0.35) : Mix(brandColor, Black, 0.58);
        var coverEndBase = coverFromMenu ? Mix(menuSource, White, 0.12) : brandColor;

        tokens["--marca"] = brandColor;
        tokens["--marca-tx"] = brandColor;
        tokens["--marca-h"] = Highlight(brandColor);
        tokens["--marca-t"] = soft;
        tokens["--fila-hover"] = hover;
        tokens["--lado-hover"] = soft;
        tokens["--marca-boton"] = button;
        tokens["--marca-boton-h"] = darkText
            ? Mix(button, veryLightButton ? Text1 : White, veryLightButton ? 0.08 : 0.18)
            : Highlight(button);
        tokens["--marca-boton-tx"] = darkText ? Text1 : White;
        if (darkText)
        {
            tokens["--marca-boton-borde"] = Readable(button, [White], GraphicMinContrast);
        }

        tokens["--portada"] = cover;
        tokens["--portada-fin"] = StepToward(
            coverEndBase,
            Black,
            candidate => ContrastRatio(White, Mix(candidate, White, 0.2)) >= TextMinContrast);
        tokens["--detalle"] = Readable(chosen, [cover], GraphicMinContrast);
        tokens["--sugerencia-tx"] = Mix(brandColor, Black, 0.3);
        tokens["--casilla-incluida"] = Mix(White, brandColor, 0.45);
        tokens["--foco"] = brandColor;
        tokens["--foco-halo"] = Mix(White, brandColor, 0.28);

        RecordPrimaryAdjustments(chosen, brandColor, button, darkText, adjustments);
        return brandColor;
    }

    private static void RecordPrimaryAdjustments(
        BrandColor chosen,
        BrandColor brandColor,
        BrandColor button,
        bool darkText,
        List<BrandAdjustment> adjustments)
    {
        if (darkText)
        {
            AddAdjustment(adjustments, BrandAdjustmentPieces.Primary, BrandAdjustmentReasons.DarkText, chosen, button);
        }
        else if (button != chosen)
        {
            AddAdjustment(adjustments, BrandAdjustmentPieces.Primary, BrandAdjustmentReasons.SlightlyDarker, chosen, button);
        }

        if (brandColor != chosen && brandColor != button)
        {
            AddAdjustment(adjustments, BrandAdjustmentPieces.Primary, BrandAdjustmentReasons.LinksDarker, chosen, brandColor);
        }

        if (ContrastRatio(brandColor, Text1) < LinkDistinctionContrast)
        {
            adjustments.Add(new BrandAdjustment(
                BrandAdjustmentPieces.Primary,
                BrandAdjustmentReasons.LinksUnderlined,
                chosen,
                brandColor));
        }
    }

    private static void ApplyMenu(
        BrandColorChoices choices,
        BrandColor primarySource,
        BrandColor brandColor,
        Dictionary<string, BrandColor> tokens,
        List<BrandAdjustment> adjustments)
    {
        if (choices.Menu is null && choices.MenuAccent is null && choices.Primary is null)
        {
            return;
        }

        var menuColor = choices.Menu ?? DefaultMenu;
        var autoAccent = choices.Primary is not null || choices.Menu is not null
            ? Mix(primarySource, InkFor(menuColor), 0.5)
            : DefaultMenuAccent;
        var surface = BuildSurface(menuColor, choices.MenuAccent ?? autoAccent);

        tokens["--lateral"] = surface.Background;
        tokens["--lateral-titulo"] = surface.Ink;
        tokens["--lateral-texto"] = surface.Text;
        tokens["--lateral-tenue"] = surface.Muted;
        tokens["--lateral-borde"] = surface.Border;
        tokens["--lateral-hover"] = surface.Hover;
        tokens["--lateral-activo"] = surface.Active;
        tokens["--lateral-separador"] = surface.Separator;
        tokens["--lateral-seleccion"] = surface.Ink == White
            ? White
            : StepToward(brandColor, Text1, candidate => ContrastRatio(candidate, surface.Active) >= TextMinContrast);
        tokens["--lateral-acento"] = surface.Accent;

        if (choices.Menu is { } chosenMenu)
        {
            AddAdjustment(adjustments, BrandAdjustmentPieces.Menu, BrandAdjustmentReasons.SlightlyShifted, chosenMenu, surface.Background);
        }

        if (choices.MenuAccent is { } chosenAccent)
        {
            var reason = surface.Ink == White ? BrandAdjustmentReasons.Lightened : BrandAdjustmentReasons.Darkened;
            AddAdjustment(adjustments, BrandAdjustmentPieces.MenuAccent, reason, chosenAccent, surface.Accent);
        }
    }

    private static void ApplyTopBar(
        BrandColor? chosenTopBar,
        BrandColor primarySource,
        Dictionary<string, BrandColor> tokens,
        List<BrandAdjustment> adjustments)
    {
        if (chosenTopBar is null || chosenTopBar == White)
        {
            return;
        }

        var surface = BuildSurface(chosenTopBar, primarySource);
        tokens["--cabecera-fondo"] = surface.Background;
        tokens["--cabecera-titulo"] = surface.Ink;
        tokens["--cabecera-texto"] = surface.Text;
        tokens["--cabecera-tenue"] = surface.Muted;
        tokens["--cabecera-borde"] = surface.Border;
        tokens["--cabecera-hover"] = surface.Hover;
        tokens["--cabecera-acento"] = surface.Accent;
        AddAdjustment(adjustments, BrandAdjustmentPieces.TopBar, BrandAdjustmentReasons.SlightlyShifted, chosenTopBar, surface.Background);
    }

    private static void ApplyHeaderAndRows(
        BrandColorChoices choices,
        BrandColor header,
        BrandColor alternateRow,
        Dictionary<string, BrandColor> tokens,
        List<BrandAdjustment> adjustments)
    {
        if (choices.Header is { } chosenHeader)
        {
            tokens["--cab"] = header;
            tokens["--borde-cab"] = Mix(header, Text1, 0.08);
            AddAdjustment(adjustments, BrandAdjustmentPieces.Header, BrandAdjustmentReasons.Lightened, chosenHeader, header);
        }

        if (choices.AlternateRow is { } chosenAlternateRow)
        {
            tokens["--fila-alterna"] = alternateRow;
            AddAdjustment(adjustments, BrandAdjustmentPieces.AlternateRow, BrandAdjustmentReasons.Lightened, chosenAlternateRow, alternateRow);
        }
    }

    private static SurfacePalette BuildSurface(BrandColor chosen, BrandColor accent)
    {
        var ink = InkFor(chosen);
        var away = ink == White ? Black : White;
        var background = StepToward(chosen, away, candidate => ContrastRatio(candidate, ink) >= TextMinContrast);
        var roomy = ContrastRatio(ink, background) >= 9.0;
        var hover = roomy ? Mix(background, ink == White ? ink : accent, 0.07) : Mix(background, away, 0.12);
        var active = roomy ? Mix(background, accent, ink == White ? 0.24 : 0.13) : Mix(background, away, 0.24);
        BrandColor[] surfaces = [background, hover, active];
        var ceiling = Math.Min(
            ContrastRatio(ink, background),
            Math.Min(ContrastRatio(ink, hover), ContrastRatio(ink, active)));
        var text = SoftText(ink, background, 0.12, 7.0, ceiling, surfaces);
        var muted = SoftText(ink, background, 0.24, TextMinContrast, ceiling, surfaces);
        var border = SurfaceLine(background, ink, 1.3);
        var separator = SurfaceLine(background, ink, 1.75);
        // Hacia la tinta de la superficie, que se lee sobre las tres: hacia el negro o el blanco a secas, en un tono medio no llega.
        var resolvedAccent = StepToward(accent, ink, candidate => IsReadable(candidate, TextMinContrast, surfaces));
        return new SurfacePalette(background, ink, hover, active, text, muted, border, separator, resolvedAccent);
    }

    private static BrandColor SoftText(
        BrandColor ink,
        BrandColor background,
        double mixAmount,
        double targetContrast,
        double ceiling,
        BrandColor[] surfaces)
    {
        var minimum = Math.Min(targetContrast, ceiling);
        return StepToward(Mix(ink, background, mixAmount), ink, candidate => IsReadable(candidate, minimum, surfaces));
    }

    private static BrandColor SurfaceLine(BrandColor background, BrandColor ink, double minContrast) =>
        StepToward(background, ink, candidate => ContrastRatio(candidate, background) >= minContrast);

    private static BrandColor StepToward(
        BrandColor color,
        BrandColor target,
        Func<BrandColor, bool> satisfies,
        int startPercent = 0)
    {
        for (var percent = startPercent; percent <= 100; percent++)
        {
            var candidate = Mix(color, target, percent / 100.0);
            if (satisfies(candidate))
            {
                return candidate;
            }
        }

        return target;
    }

    private static BrandColor Readable(BrandColor color, BrandColor[] backgrounds, double minContrast = TextMinContrast)
    {
        var target = ContrastRatio(Black, backgrounds[0]) >= ContrastRatio(White, backgrounds[0]) ? Black : White;
        return StepToward(color, target, candidate => IsReadable(candidate, minContrast, backgrounds));
    }

    private static BrandColor Tint(BrandColor color, double minLuminance) =>
        StepToward(
            color,
            White,
            candidate => RelativeLuminance(candidate) >= minLuminance,
            RelativeLuminance(color) < minLuminance ? 80 : 0);

    private static BrandColor Highlight(BrandColor color) =>
        Mix(color, ContrastRatio(White, color) >= 12.0 ? White : Black, 0.16);

    private static BrandColor InkFor(BrandColor background) =>
        ContrastRatio(White, background) >= ContrastRatio(Text1, background) ? White : Text1;

    private static bool IsReadable(BrandColor candidate, double minContrast, BrandColor[] backgrounds)
    {
        foreach (var background in backgrounds)
        {
            if (ContrastRatio(candidate, background) < minContrast)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreAllReadable(BrandColor[] inks, BrandColor background, double minContrast)
    {
        foreach (var ink in inks)
        {
            if (ContrastRatio(ink, background) < minContrast)
            {
                return false;
            }
        }

        return true;
    }

    private static void AddAdjustment(
        List<BrandAdjustment> adjustments,
        string piece,
        string reason,
        BrandColor chosen,
        BrandColor used)
    {
        if (reason == BrandAdjustmentReasons.DarkText || IsNoticeable(chosen, used))
        {
            adjustments.Add(new BrandAdjustment(piece, reason, chosen, used));
        }
    }

    private static bool IsNoticeable(BrandColor first, BrandColor second) =>
        Math.Abs(first.Red - second.Red) > 10
        || Math.Abs(first.Green - second.Green) > 10
        || Math.Abs(first.Blue - second.Blue) > 10;

    private static double ChannelLuminance(byte channel)
    {
        var value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static byte MixChannel(byte from, byte to, double amount) =>
        (byte)Math.Round(from + (to - from) * amount, MidpointRounding.AwayFromZero);

    private readonly record struct SurfacePalette(
        BrandColor Background,
        BrandColor Ink,
        BrandColor Hover,
        BrandColor Active,
        BrandColor Text,
        BrandColor Muted,
        BrandColor Border,
        BrandColor Separator,
        BrandColor Accent);
}
