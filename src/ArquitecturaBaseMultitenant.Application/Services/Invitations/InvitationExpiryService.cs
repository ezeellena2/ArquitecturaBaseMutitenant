using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// Consume el aviso de cada vencimiento (<see cref="CheckInvitationExpiries"/>): registra con <see cref="InvitationExpiryWriter"/> lo que
/// venció pendiente en la organización y nadie cerró todavía. Una tanda por aviso: si queda más, deja el siguiente en la misma transacción.
/// </summary>
internal sealed class InvitationExpiryService(
    IInvitationRepository invitations,
    InvitationExpiryWriter expiries,
    IMessageQueue queue,
    ITenantContext tenant,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<InvitationExpiryService> logger) : IInvitationExpiryService
{
    internal const int BatchSize = 100;

    /// <summary>Cuántas fechas mira de una vez al arrancar: cargar miles de personas deja una distinta por cada una.</summary>
    internal const int DatesPageSize = 1_000;

    /// <summary>Lo que tarda en volver a mirarse una invitación que otra transacción está cerrando.</summary>
    internal static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(30);

    public Task<Result> ConsumeAsync(CheckInvitationExpiries message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "CheckInvitationExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ArgumentNullException.ThrowIfNull(message);
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            // Llegó antes de hora: algún reloj está corrido. Todavía no venció nada, y la cola vuelve a probar con sus esperas. Dejar otro aviso
            // saldría con el mismo reloj, y se repetiría sin pausa hasta la hora.
            if (message.DueUtc > nowUtc) throw Invariant.Broken("An invitation expiry notice arrived before its time: a clock is off.");
            var expired = await invitations.ListUnrecordedExpiriesAsync(nowUtc, BatchSize, ct);
            var recorded = await expiries.RecordAsync(expired, nowUtc, ct);
            // Una tanda llena puede dejar otras. Si no registró ninguna traería las mismas, y espera como lo que otra transacción está
            // cerrando: si la otra la cierra, no hay nada que registrar.
            if (expired.Count == BatchSize && recorded > 0) await queue.SendAsync(message, ct);
            else if (recorded < expired.Count) await queue.SendAsync(message, BusyWait, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result<DateTime?>> RequestPendingAsync(DateTime? after, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<DateTime?>(logger, timeProvider, "RequestPendingInvitationExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            // Para todo lo que ya venció alcanza con un aviso, que sale enseguida.
            if (after is null && await invitations.ListUnrecordedExpiryDatesAsync(after: null, limit: 1, ct) is [var first] && first <= nowUtc)
                await SendAsync(first);
            var dates = await invitations.ListUnrecordedExpiryDatesAsync(after ?? nowUtc, DatesPageSize, ct);
            foreach (var date in dates.DistinctBy(date => CheckInvitationExpiries.For(tenant.RequiredTenantId, date))) await SendAsync(date);
            return Result.Success<DateTime?>(dates.Count < DatesPageSize ? null : dates[^1]);

            Task SendAsync(DateTime expiresAtUtc)
            {
                var expiry = CheckInvitationExpiries.For(tenant.RequiredTenantId, expiresAtUtc);
                return queue.SendAtAsync(expiry, expiry.DueUtc, nowUtc, ct);
            }
        }, CommitPolicy.OnSuccess, cancellationToken));
}
