using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Inspecciona contenido desde el principio de un stream seekable, sin apropiarse del stream.</summary>
public interface IFileContentInspector
{
    Task<FileContentInspection?> InspectAsync(Stream content, CancellationToken ct);
    Task<FileContentInspection?> InspectForPrivateDocumentReviewAsync(Stream content, CancellationToken ct) => InspectAsync(content, ct);
    Task<Stream?> CreateThumbnailAsync(Stream content, CancellationToken ct);
    Task<FileContentInspection?> SanitizeImageAsync(Stream content, Stream destination, ImageSanitization options, CancellationToken ct);
}
