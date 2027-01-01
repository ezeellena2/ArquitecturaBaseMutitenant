using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Alta desde el consumidor. Tras bloquear la cuenta vuelve a validar y recuperar antes de escribir.</summary>
internal interface IHelpdeskChatOrderService
{
    Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>>> CreateFromChatAsync(HelpdeskChatSubmission order,
        IReadOnlyList<HelpdeskCapture> captures,
        Func<CancellationToken, Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>?>>> recover, CancellationToken ct);
}
