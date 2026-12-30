using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Listas y detalle de la organización. La repetición del alta solo recupera el recibo del mismo período.</summary>
public interface IHelpdeskRequestQueryService
{
    Task<Result<HelpdeskRequestPageResponse>> ListOwnAsync(HelpdeskRequestsQuery query, CancellationToken ct);
    Task<Result<HelpdeskRequestPageResponse>> ListAsync(HelpdeskRequestsQuery query, CancellationToken ct);
    Task<Result<HelpdeskChannelPage>> ListForChannelAsync(HelpdeskRequestsQuery query, bool own, CancellationToken ct);
    Task<Result<HelpdeskRequestListItemResponse>> GetSummaryAsync(Guid id, CancellationToken ct);
    Task<Result<HelpdeskRequestDetailResponse>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<HelpdeskCreatedResponse>> GetOwnReceiptAsync(Guid id, CancellationToken ct);
}
