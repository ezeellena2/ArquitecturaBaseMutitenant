using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Entrega una sola vez el archivo confirmado al alta del pedido, bajo el bloqueo de la cuenta.</summary>
public interface IHelpdeskVideoAttachmentRepository
{
    Task<Guid?> ConsumeAsync(Guid grantId, FileUploadOwner owner, CancellationToken ct);
}
