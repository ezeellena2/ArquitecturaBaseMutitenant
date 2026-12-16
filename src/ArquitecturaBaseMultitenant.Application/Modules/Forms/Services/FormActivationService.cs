using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormActivationService(ITenantContext tenant, FormActionModuleGuard module, FormActivationWriter writer,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<FormActivationService> logger) : IFormActivationService
{
    public Task<Result> ConsumeAsync(ResumeFormActivation message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ResumeFormActivation", async () =>
        {
            if (message.TenantId is null || tenant.TenantId != message.TenantId || message.ActivatedAtUtc.Kind != DateTimeKind.Utc
                || !await module.IsEnabledAsync(ct)) return Result.Success();

            return await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await writer.WritePageAsync(message, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });
}
