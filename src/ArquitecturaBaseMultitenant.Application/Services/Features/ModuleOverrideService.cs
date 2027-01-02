using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Autoriza el acceso al espacio antes de la transacción y conserva el motivo en la misma escritura.</summary>
internal sealed class ModuleOverrideService(PlatformActionGuard guard, ModuleOverrideWriter writer,
    PlatformLimitListBuilder limits, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<ModuleOverrideService> logger) : IModuleOverrideService
{
    public Task<Result<IReadOnlyList<PlatformLimitResponse>>> ListAsync(Guid tenantId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ListModuleLimits", () => limits.ListAsync(tenantId, ct));

    public Task<Result<VersionResponse>> SetAsync(Guid tenantId, string key, SetModuleLimitRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "SetModuleLimitOverride", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await SetAsync(tenantId, key, request.Value!, request.ExpiresOn, request.Version!.Value, request.Reason!, ct);
        });

    public Task<Result> RemoveAsync(Guid tenantId, string key, uint? version, string? reason, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RemoveModuleLimitOverride", async () =>
        {
            if (await validator.ValidateAsync(new RemoveModuleLimitRequest(version, reason), ct) is { } invalid) return Result.Failure(invalid);
            return await RemoveAsync(tenantId, key, version!.Value, reason!, ct);
        });

    internal async Task<Result<VersionResponse>> SetAsync(Guid tenantId, string key, ModuleLimitValue value, DateOnly? expiresOn,
        uint version, string reason, CancellationToken ct) =>
        value is null ? RequestErrors.InvalidRequest : VersionResponse.Of(await SaveAsync(tenantId, key, value, expiresOn, version, reason, ct));

    internal async Task<Result> RemoveAsync(Guid tenantId, string key, uint version, string reason, CancellationToken ct)
    {
        var result = await SaveAsync(tenantId, key, null, null, version, reason, ct);
        return result.IsFailure ? Result.Failure(result.Error) : Result.Success();
    }

    private async Task<Result<TenantLimitOverride>> SaveAsync(Guid tenantId, string key, ModuleLimitValue? value, DateOnly? expiresOn,
        uint version, string reason, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > TextLimits.Description
            || string.IsNullOrWhiteSpace(key) || key.Length > TenantLimitOverride.MaxKeyLength
            || value?.Count is < 0 || expiresOn == DateOnly.MaxValue) return RequestErrors.InvalidRequest;
        var entered = await guard.EnterBusinessAsync(tenantId, reason.Trim(), ct);
        if (entered.IsFailure) return entered.Error;
        using var lease = entered.Value;
        return await unitOfWork.ExecuteInTransactionAsync(token =>
            writer.WriteAsync(tenantId, key, value, expiresOn, version, reason.Trim(), lease.OperatorId, token),
            CommitPolicy.OnSuccess, ct);
    }
}
