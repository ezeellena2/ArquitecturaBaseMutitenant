using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed partial class IntegrationCredentialActivityService(IIntegrationCredentialSecretRepository secrets,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<IntegrationCredentialActivityService> logger)
    : IIntegrationCredentialActivityService
{
    public Task RecordUseAsync(Guid credentialId, string prefix, DateTime? lastUsedAtUtc, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync(logger, clock, "RecordIntegrationCredentialUse", async () =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (lastUsedAtUtc > nowUtc - IntegrationCredentialSecret.UsageWriteInterval) return Result.Success();

            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await secrets.RecordUseAsync(credentialId, prefix, nowUtc, ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                LastUseFailed(logger);
                return Result.Success();
            }
        });

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not update the last use of an integration credential.")]
    private static partial void LastUseFailed(ILogger logger);
}
