using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Decide el destino desde reservas del servidor. Solo el dueño del caso de uso reserva la clave y confirma el archivo.</summary>
public interface IFileUploadGrants
{
    FileUploadGrant? Resolve(FileUploadGrant reserved, FileUploadGrant? previous);

    /// <summary>El llamador relee la reserva vigente con la identidad autorizada antes y después de almacenar.</summary>
    Task<FileUploadBlock?> StageAsync(FileUploadGrant grant, int index, Stream content,
        Func<CancellationToken, Task<FileUploadGrant?>> authorizedGrant, CancellationToken ct);
}
