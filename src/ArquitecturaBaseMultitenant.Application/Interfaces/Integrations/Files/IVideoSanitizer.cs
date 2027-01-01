namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Solo escribe una salida nueva sin ubicación y acotada a maxBytes. Devuelve la duración verificada o nulo si no puede garantizarlo.</summary>
public interface IVideoSanitizer
{
    bool IsAvailable { get; }
    Task<TimeSpan?> SanitizeAsync(Stream source, Stream clean, string mediaType, long maxBytes, CancellationToken ct);
}
