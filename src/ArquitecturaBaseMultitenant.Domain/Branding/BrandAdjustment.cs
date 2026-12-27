using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Aviso emitido por la regla de marca cuando un color elegido se ajusta o subraya para cumplir el contraste.</summary>
public sealed record BrandAdjustment(string Piece, string Reason, BrandColor Chosen, BrandColor Used);

/// <summary>Identificadores cerrados de las piezas que puede informar un aviso de la regla de marca.</summary>
public static class BrandAdjustmentPieces
{
    public const string Primary = "primary";
    public const string Menu = "menu";
    public const string MenuAccent = "menuAccent";
    public const string TopBar = "topBar";
    public const string Header = "header";
    public const string AlternateRow = "alternateRow";
}

/// <summary>Motivos cerrados de los avisos que devuelve la regla de contraste de marca.</summary>
public static class BrandAdjustmentReasons
{
    public const string DarkText = "darkText";
    public const string SlightlyDarker = "slightlyDarker";
    public const string LinksDarker = "linksDarker";
    public const string SlightlyShifted = "slightlyShifted";
    public const string Lightened = "lightened";
    public const string Darkened = "darkened";
    public const string LinksUnderlined = "linksUnderlined";
}
