using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Expone los topes y recibe el alta de una persona o de una integración sin suplantar membresías.</summary>
public interface IHelpdeskRequestService
{
    Task<Result<HelpdeskLimitsResponse>> GetLimitsAsync(CancellationToken ct);

    /// <summary>Los mismos topes y si la app puede clasificar el pedido. Puede consultar a Jira: nunca dentro de una transacción.</summary>
    Task<Result<HelpdeskLimitsResponse>> GetFormLimitsAsync(CancellationToken ct);

    Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>>> CreateAsync(CreateHelpdeskRequest request,
        string? screen, string? screenPath, IReadOnlyList<HelpdeskCapture> captures, CancellationToken ct);

    /// <summary>
    /// El pedido compartido que la persona confirmó con el botón de su WhatsApp. Sin capturas ni datos de pantalla. Deja su comprobante y una
    /// entrada de auditoría con el canal, sin el título ni el texto.
    /// </summary>
    Task<Result<AssistantActionWriteResult>> CreateFromLinkedChannelAsync(CreateHelpdeskRequest request, CancellationToken ct);

    Task<Result<IdempotentReplayResponse>> CreateForIntegrationAsync(CreateHelpdeskRequest request, CancellationToken ct);
}
