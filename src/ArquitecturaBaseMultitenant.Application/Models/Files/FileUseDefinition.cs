using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Un tipo registrado puede acotar el tope que trae el dueño, por ejemplo el límite de Meta.</summary>
public sealed record FileUseDefinition(string Key, IReadOnlyDictionary<string, long?> Types, bool CreateImageThumbnail)
{
    public IStoredFileReadPolicy? ReadPolicy { get; init; }
    /// <summary>Además del archivo propio, admite uno compartido con un vínculo activo al recurso autorizado.</summary>
    public bool AllowsRetainedReferences { get; init; }
    /// <summary>Si se indica, endereza y vuelve a codificar cada imagen sin metadatos de cámara, achicándola de forma opcional.</summary>
    public ImageSanitization? ImageSanitization { get; init; }
    /// <summary>Cuando un uso exige variantes, el servicio debe elegir una de estas políticas de imagen.</summary>
    public IReadOnlyDictionary<string, ImageSanitization>? ImageVariants { get; init; }
}

/// <summary>Indica que las imágenes se enderezan y vuelven a codificar sin metadatos, con un tope opcional de medidas.</summary>
public sealed record ImageSanitization
{
    /// <summary>Limpia la imagen sin modificar sus medidas finales.</summary>
    public static ImageSanitization KeepSize { get; } = new();

    public int? MaxWidth { get; }
    public int? MaxHeight { get; }
    public int? MaxInputSide { get; init; }
    /// <summary>Solo admite cuadrados desde este lado y los lleva al tamaño exacto de salida.</summary>
    public int? MinSquareSide { get; init; }
    public bool RequirePng { get; init; }
    public long? MaxOutputBytes { get; init; }
    public bool MeasureLuminance { get; init; }

    public ImageSanitization(int? maxWidth = null, int? maxHeight = null)
    {
        if (maxWidth is not null) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWidth.Value, nameof(maxWidth));
        if (maxHeight is not null) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHeight.Value, nameof(maxHeight));
        MaxWidth = maxWidth;
        MaxHeight = maxHeight;
    }
}
