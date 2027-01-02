namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>
/// El membrete de lo que una organización le manda a alguien, como un correo o un PDF. Con la organización suspendida o la
/// página bloqueada por Plataforma trae solo el nombre.
/// </summary>
public sealed record OrganizationLetterhead(string Name)
{
    public string? Contact { get; init; }

    public LetterheadLogo? Logo { get; init; }

    /// <summary>El color principal en <c>#RRGGBB</c>, que se lee sobre blanco. Sin color, el que usa la aplicación.</summary>
    public string? Color { get; init; }

    public override string ToString() => nameof(OrganizationLetterhead);
}

/// <summary>El logo del membrete. Con <paramref name="Plate"/> va sobre ese color, porque sobre blanco se pierde.</summary>
public sealed record LetterheadLogo(BrandImageContent Content, int? Width, int? Height, string? Plate)
{
    /// <summary>Uno casi cuadrado lleva el nombre al lado. Uno apaisado va solo.</summary>
    public bool NeedsName => Width is not { } width || Height is not { } height || width < 2 * height;

    public override string ToString() => nameof(LetterheadLogo);
}
