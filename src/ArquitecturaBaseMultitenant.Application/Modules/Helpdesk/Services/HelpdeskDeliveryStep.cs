using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El turno separa las llamadas al proveedor de las dos transacciones de entrega.</summary>
internal sealed class HelpdeskDeliveryStep(IHelpdeskDeliveryService delivery, HelpdeskTicketIssuer issuer,
    HelpdeskSyncGuard guard, IHelpdeskInboxService inbox, ILogger<HelpdeskDeliveryStep> logger, TimeProvider clock)
    : IHelpdeskSyncStep
{
    public Task<Result> ExecuteAsync(Guid requestId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeliverHelpdeskRequest", async () =>
        {
            var ready = await delivery.PrepareAsync(requestId, ct);
            if (ready.IsFailure) return ready.Error;
            if (ready.Value is not { } work) return Result.Success();
            if (!await guard.IsEnabledAsync(ct))
                return Error.ServiceUnavailable("Http.ServiceUnavailable", "Support delivery is not available.");
            var reply = work switch
            {
                { Draft: { } draft } => await issuer.CreateAsync(draft, ct),
                { JiraId: { } id } => await issuer.ReadAsync(work.Target, id, ct),
                _ => await issuer.FindAsync(work.Target, ct),
            };
            var saved = await delivery.RecordAsync(work, reply, ct);
            return saved.IsFailure ? saved.Error : await inbox.PublishAsync(requestId, ct);
        });
}
