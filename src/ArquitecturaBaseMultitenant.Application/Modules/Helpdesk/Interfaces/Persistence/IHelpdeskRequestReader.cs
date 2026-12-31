using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Lecturas acotadas a la organización actual. El contenido de un pedido se lee bajo el alcance ya autorizado.</summary>
public interface IHelpdeskRequestReader
{
    Task<HelpdeskRequestPageRow> ListAsync(HelpdeskRequestsQuery query, HelpdeskReadAccess access, bool own,
        string? privateTitle, CancellationToken ct);
    Task<HelpdeskRequestListItemResponse?> FindSummaryAsync(Guid id, HelpdeskRequestScope scope, CancellationToken ct);
    Task<HelpdeskRequestAccessRow?> FindScopeAsync(Guid id, CancellationToken ct, HelpdeskMemberAccess? member = null);
    Task<HelpdeskRequestAccessRow?> FindCaptureScopeAsync(Guid id, Guid fileId, CancellationToken ct,
        HelpdeskMemberAccess? member = null);
    Task<IReadOnlyList<Guid>> ListFollowerIdsAsync(Guid requestId, Guid? afterUserId, int limit, CancellationToken ct);
    Task<HelpdeskRequestDetailResponse?> FindDetailAsync(Guid id, HelpdeskRequestScope scope, CancellationToken ct);
    Task<HelpdeskConversationStateRow?> ConversationAsync(Guid id, HelpdeskMemberAccess member, CancellationToken ct);
    Task<string?> FindTitleAsync(Guid id, HelpdeskRequestScope scope, CancellationToken ct);
}
