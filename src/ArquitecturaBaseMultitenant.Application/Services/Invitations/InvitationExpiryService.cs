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
/// Consume el aviso de cada vencimiento (<see cref="CheckInvitationExpiries"/>): registra con <see cref="InvitationExpiryWriter"/> todo lo
/// que venció pendiente en la organización y nadie cerró todavía, de a una tanda por transacción.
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
        OperationLog.RunAsync(logger, timeProvider, "CheckInvitationExpiries", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            for (var more = true; more;)
            {
                var recorded = await RecordBatchAsync(cancellationToken);
                if (recorded.IsFailure) return recorded;
                more = recorded.Value;
            }

            // Sin registrar todavía, porque otra transacción la está cerrando o porque el reloj de esta copia atrasa: vuelve enseguida. Si la
            // otra la cierra, no hay nada que registrar.
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                if (await invitations.HasUnrecordedExpiryAsync(message.DueUtc, ct)) await queue.SendAsync(message, BusyWait, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> RequestPendingAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RequestPendingInvitationExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var dates = await invitations.ListUnrecordedExpiryDatesAsync(ct);
            // Todo lo que ya venció se registra con un solo aviso.
            foreach (var expiry in dates.Select(date => CheckInvitationExpiries.For(tenant.RequiredTenantId, date > nowUtc ? date : nowUtc)).Distinct())
                await queue.SendAtAsync(expiry, expiry.DueUtc, nowUtc, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    /// <summary>Verdadero si puede quedar otra tanda: vino llena y registró algo. Una llena que no registró ninguna traería las mismas.</summary>
    private Task<Result<bool>> RecordBatchAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async ct =>
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var expired = await invitations.ListUnrecordedExpiriesAsync(nowUtc, BatchSize, ct);
            var recorded = await expiries.RecordAsync(expired, nowUtc, ct);
            return expired.Count == BatchSize && recorded > 0;
        }, CommitPolicy.OnSuccess, cancellationToken);
}
