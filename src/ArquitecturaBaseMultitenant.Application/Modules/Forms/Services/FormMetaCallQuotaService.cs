using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Tope de negocio de consultas interactivas a Meta por organización y minuto (<c>Forms:MetaCalls:PerOrganizationPerMinute</c>, E14 §3 y
/// §12): cuenta en <c>platform.FormMetaCallCounters</c> dentro de su propia UoW y purga los minutos viejos de esa organización antes de
/// llamar al canal fuera de transacción.
/// </summary>
internal sealed class FormMetaCallQuotaService(
    IFormPublicationRepository repository,
    ITenantContext tenantContext,
    IOptions<FormsOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<FormMetaCallQuotaService> logger) : IFormMetaCallQuotaService
{
    public Task<Result> AdmitAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "AdmitFormMetaCall", async () =>
        {
            var tenantId = tenantContext.RequiredTenantId;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var minuteUtc = new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, nowUtc.Minute, 0, DateTimeKind.Utc);
            var cleanupBeforeUtc = minuteUtc.AddMinutes(-1);
            var limit = options.Value.MetaCalls.PerOrganizationPerMinute;

            var admitted = await unitOfWork.ExecuteInTransactionAsync(
                async ct => Result.Success(
                    await repository.TryIncrementMetaCallCounterAsync(tenantId, minuteUtc, cleanupBeforeUtc, limit, ct)),
                CommitPolicy.OnSuccess,
                cancellationToken);
            if (admitted.IsFailure) return admitted.Error;
            if (admitted.Value) return Result.Success();

            var retryAfter = Math.Max(1, (int)Math.Ceiling((minuteUtc.AddMinutes(1) - nowUtc).TotalSeconds));
            return FormPublicationErrors.MetaTooManyCalls(retryAfter);
        });
}
