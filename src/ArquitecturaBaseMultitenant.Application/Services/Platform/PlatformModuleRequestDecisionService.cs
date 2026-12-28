using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Entra a la organización con el permiso de módulos antes de abrir la transacción de la decisión.</summary>
internal sealed class PlatformModuleRequestDecisionService(IPlatformModuleRequestReader requests,
    IFeatureCatalog catalog, PlatformActionGuard guard, ModuleRequestDecisionWriter writer, IUnitOfWork unitOfWork,
    IRequestValidator validator, TimeProvider clock, ILogger<PlatformModuleRequestDecisionService> logger)
    : IPlatformModuleRequestDecisionService
{
    public Task<Result<VersionResponse>> ApproveAsync(Guid id, ApproveModuleRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "ApprovePlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await DecideAsync(id, request.Version!.Value, request.Reason!, true, request.ExpiresOn, ct);
        });

    public Task<Result<VersionResponse>> RejectAsync(Guid id, RejectModuleRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RejectPlatformModule", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await DecideAsync(id, request.Version!.Value, request.PublicReason!, false, null, ct);
        });

    private async Task<Result<VersionResponse>> DecideAsync(Guid id, uint version, string reason, bool approve,
        DateOnly? expiresOn, CancellationToken ct)
    {
        var installed = catalog.All.Where(module => module.Supports(TenantKind.Business)).ToDictionary(module => module.Key);
        var target = await requests.FindTargetAsync(id, [.. installed.Keys], ct);
        if (target is null) return ModuleRequestErrors.NotFound;
        var entered = await guard.EnterBusinessAsync(target.TenantId, reason, ct, PlatformPermissions.Modules.Manage);
        if (entered.IsFailure) return entered.Error;
        using var lease = entered.Value;
        var result = await unitOfWork.ExecuteInTransactionAsync(work => writer.DecideAsync(id, target.TenantId,
            installed[target.Key], lease.OperatorId, version, reason, approve, expiresOn, work), CommitPolicy.OnSuccess, ct);
        return VersionResponse.Of(result);
    }
}
