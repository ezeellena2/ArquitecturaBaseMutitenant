namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Las dos imágenes que una organización puede subir a su marca.</summary>
public enum BrandImageKind { Logo, Icon }

/// <summary>Si la imagen se pierde sobre un fondo oscuro o sobre uno claro, y necesita otro detrás.</summary>
public enum BrandImageTone { Neutral, Dark, Light }

/// <summary>Una imagen ya limpia: su archivo, sus medidas y su luz.</summary>
public sealed record BrandImage(Guid FileId, int Width, int Height, BrandImageTone Tone)
{
    // Menos de 2 a 1 contra el blanco, o contra el menú de fábrica (#232A32).
    private const double LightFrom = 0.475;
    private const double DarkUntil = 0.096;

    /// <summary>Clasifica la luz relativa de los píxeles visibles, entre cero y uno.</summary>
    public static BrandImageTone ToneOf(double relativeLuminance) => relativeLuminance switch
    {
        >= LightFrom => BrandImageTone.Light,
        <= DarkUntil => BrandImageTone.Dark,
        _ => BrandImageTone.Neutral,
    };
}
