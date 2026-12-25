using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// La vuelta horaria de <see cref="InvitationExpiryWriter"/>: las invitaciones que vencieron pendientes y nadie cerró todavía, de a
/// una tanda por transacción.
/// </summary>
internal sealed class InvitationExpiryService(
    IInvitationRepository invitations,
    InvitationExpiryWriter expiries,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<InvitationExpiryService> logger) : IInvitationExpiryService
{
    internal const int BatchSize = 100;

    public Task<Result<bool>> RecordExpiredAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RecordExpiredInvitations", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async ct =>
            {
                var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                var expired = await invitations.ListUnrecordedExpiriesAsync(nowUtc, BatchSize, ct);
                var recorded = await expiries.RecordAsync(expired, nowUtc, ct);
                // Una tanda llena que no registró ninguna traería otra vez las mismas: quedan para la vuelta siguiente.
                return expired.Count == BatchSize && recorded > 0;
            }, CommitPolicy.OnSuccess, cancellationToken));
}
