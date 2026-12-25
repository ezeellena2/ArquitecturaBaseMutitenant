using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// ADR 0062: las invitaciones de la organización activa se borran a los días que fija Plataforma (272, 30 por defecto). Las
/// aceptadas y las revocadas, desde que se cerraron y salvo la última de cada destino de cada persona invitada: conservarla deja que
/// la auditoría de la organización siga nombrando por su correo a quien no tiene nombre. Las que vencieron sin aceptarse, desde que
/// vencieron, con lo mismo que al revocarlas y salvo las de quien un módulo pide conservar (<see cref="ExpiredInvitationRemover"/>).
/// Una vigente, nunca. Corre en el alcance de la organización, con RLS, un borrado por transacción.
/// </summary>
internal sealed class InvitationRetentionService(
    IInvitationRetentionRepository retention,
    IPlatformSettingsReader settings,
    ExpiredInvitationRemover expired,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<InvitationRetentionService> logger) : IInvitationRetentionService
{
    public Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredClosedAsync(CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<IReadOnlyList<Guid>>(logger, timeProvider, "DiscoverExpiredClosedInvitations", async () =>
            Result.Success(await retention.ListOrganizationIdsWithExpiredClosedAsync(await CutoffAsync(cancellationToken), cancellationToken)));

    public Task<Result<RetentionBatch>> PurgeClosedAsync(RetentionCursor? after, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "PurgeClosedInvitations", async () =>
        {
            var closedBeforeUtc = await CutoffAsync(cancellationToken);
            return await unitOfWork.ExecuteInTransactionAsync(async ct => Result.Success(
                    await retention.DeleteClosedAsync(closedBeforeUtc, after, IdentityRetentionPolicy.BatchSize, ct)),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<ExpiredInvitationPage>> ListExpiredAsync(RetentionCursor? after, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync(logger, timeProvider, "ListExpiredInvitations", async () =>
            Result.Success(await expired.ListAsync(await CutoffAsync(cancellationToken), after, cancellationToken)));

    // Va de a una: el total lo registra el trabajo.
    public Task<Result<bool>> PurgeExpiredAsync(ExpiredInvitationRow invitation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        return OperationLog.RunQuietAsync(logger, timeProvider, "PurgeExpiredInvitation", async () =>
        {
            var expiredBeforeUtc = await CutoffAsync(cancellationToken);
            return await unitOfWork.ExecuteInTransactionAsync(ct => expired.RemoveAsync(invitation, expiredBeforeUtc, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });
    }

    // 272: el plazo sale de «Privacidad y retención» de Plataforma en cada lote.
    private async Task<DateTime> CutoffAsync(CancellationToken cancellationToken) =>
        IdentityRetentionPolicy.InvitationsClosedBeforeUtc(timeProvider.GetUtcNow().UtcDateTime,
            await settings.FindRetentionPeriodsAsync(cancellationToken));
}
