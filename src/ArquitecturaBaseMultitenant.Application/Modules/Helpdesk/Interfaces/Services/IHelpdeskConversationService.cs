using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Recibe la respuesta en la organización actual. Solo el turno común habla con el proveedor.</summary>
public interface IHelpdeskConversationService
{
    Task<Result<HelpdeskMessageResponse>> ReplyAsync(Guid id, HelpdeskReplyRequest request, CancellationToken ct);
    /// <summary>El identificador del mensaje guardado, que es lo que prueba el comprobante.</summary>
    Task<Result<Guid>> ConfirmAsync(Guid id, HelpdeskConfirmationRequest request, CancellationToken ct);
    Task<Result> RefreshAsync(Guid id, CancellationToken ct);
}
