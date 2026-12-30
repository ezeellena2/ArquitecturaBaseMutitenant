using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Reserva o recupera un destino privado para la persona que presenta el pedido.</summary>
public interface IHelpdeskVideoReservationService
{
    Task<Result<IdempotentReplayResponse<HelpdeskVideoGrantResponse>>> ReserveAsync(long byteLength, string mediaType,
        Guid? previousGrantId, CancellationToken ct);

    Task<Result<HelpdeskVideoGrantResponse>> GetReceiptAsync(Guid grantId, CancellationToken ct);
}
