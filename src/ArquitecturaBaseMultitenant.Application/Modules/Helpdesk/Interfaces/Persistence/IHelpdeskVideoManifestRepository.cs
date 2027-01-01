using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Actualiza solo la reserva vigente bajo el bloqueo de cuenta. Nunca publica una ubicación de almacenamiento.</summary>
public interface IHelpdeskVideoManifestRepository
{
    /// <summary>Una parte por índice. La anterior sigue provisional en el diario hasta su limpieza.</summary>
    Task ReplaceAsync(FileUploadBlock block, CancellationToken ct);

    /// <summary>Vincula el único archivo verificado a la reserva. El pedido consume la reserva después.</summary>
    void Complete(Guid grantId, Guid fileId);
}
