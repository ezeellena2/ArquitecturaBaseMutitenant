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

    /// <summary>Lo que tarda en volver a mirarse una invitación que otra transacción está cerrando.</summary>
    internal static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(30);

    public Task<Result> ConsumeAsync(CheckInvitationExpiries message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "CheckInvitationExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ArgumentNullException.ThrowIfNull(message);
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            // Llegó antes de hora: el reloj de esta copia atrasa.
            if (message.DueUtc > nowUtc)
            {
                await queue.SendAtAsync(message, message.DueUtc, nowUtc, ct);
                return Result.Success();
            }

            var expired = await invitations.ListUnrecordedExpiriesAsync(nowUtc, BatchSize, ct);
            var recorded = await expiries.RecordAsync(expired, nowUtc, ct);
            // Una tanda llena puede dejar otras. Si no registró ninguna traería las mismas, y espera como lo que otra transacción está
            // cerrando: si la otra la cierra, no hay nada que registrar.
            if (expired.Count == BatchSize && recorded > 0) await queue.SendAsync(message, ct);
            else if (recorded < expired.Count) await queue.SendAsync(message, BusyWait, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result> RequestPendingAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RequestPendingInvitationExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var dates = await invitations.ListUnrecordedExpiryDatesAsync(ct);
            // Para todo lo que ya venció alcanza con un aviso, que sale enseguida.
            var overdue = dates.Where(date => date <= nowUtc).Order().Take(1);
            foreach (var expiry in dates.Where(date => date > nowUtc).Concat(overdue)
                .Select(date => CheckInvitationExpiries.For(tenant.RequiredTenantId, date)).Distinct())
                await queue.SendAtAsync(expiry, expiry.DueUtc, nowUtc, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));
}
