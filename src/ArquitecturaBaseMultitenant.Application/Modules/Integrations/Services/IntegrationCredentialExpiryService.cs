using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>
/// Avisa de las credenciales que entraron en su última semana (trabajo 10), una sola vez por vencimiento. Una tanda por aviso: si queda más,
/// deja el siguiente en la misma transacción.
/// </summary>
internal sealed class IntegrationCredentialExpiryService(IIntegrationCredentialExpiryRepository expiries, IntegrationCredentialExpiryIssuer issuer,
    IPlatformTenantFeatureAvailability features, ITenantContext tenant, ILiveNoticeOutbox liveNotices, IMessageQueue queue, IUnitOfWork unitOfWork,
    TimeProvider timeProvider, ILogger<IntegrationCredentialExpiryService> logger) : IIntegrationCredentialExpiryService
{
    private const int BatchSize = 100;

    public Task<Result> ConsumeAsync(CheckIntegrationCredentialExpiries message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "NotifyExpiringIntegrationCredentials", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            // Con el módulo apagado no se avisa ni se marca nada: prenderlo deja otro aviso.
            if (!await features.IsBusinessModuleEnabledAsync(tenant.RequiredTenantId, IntegrationsFeature.Key, cancellationToken))
                return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                if (await NotifyBatchAsync(message.DueUtc, ct) == BatchSize) await queue.SendAsync(message, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> RequestPendingAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RequestPendingCredentialExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await issuer.SchedulePendingAsync(ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    /// <summary>Cuántas avisó: una tanda llena puede dejar otras.</summary>
    private async Task<int> NotifyBatchAsync(DateTime dueUtc, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        // Si el reloj de esta copia atrasa apenas, igual vale la fecha del aviso.
        var cutoffUtc = (dueUtc > nowUtc ? dueUtc : nowUtc).AddDays(IntegrationCredential.ExpiryNoticeDays);
        var address = LiveNoticeAddress.Tenant(tenant.RequiredTenantId);
        var notified = 0;
        foreach (var secret in await expiries.LockUnreportedAsync(nowUtc, cutoffUtc, BatchSize, ct))
        {
            if (!secret.RecordExpiryNotice()) continue;
            liveNotices.Add(address, new LiveNotice(LiveNoticeKind.IntegrationCredentialExpiry, secret.CredentialId));
            notified++;
        }

        return notified;
    }
}
