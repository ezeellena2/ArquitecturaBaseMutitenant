using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Arma un video privado fuera de la transacción. Solo el dueño del vínculo puede confirmar luego el diario.</summary>
public interface IVideoAssembler
{
    Task<VerifiedFile?> PrepareAsync(VideoUploadParts input, Func<CancellationToken, Task<FileUploadGrant?>> authorizedGrant,
        CancellationToken ct);
}
