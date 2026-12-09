using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Inspecciona contenido desde el principio de un stream seekable, sin apropiarse del stream.</summary>
public interface IFileContentInspector
{
    FileContentInspection? Inspect(Stream content);
    Task<Stream?> CreateThumbnailAsync(Stream content, CancellationToken ct);
}
