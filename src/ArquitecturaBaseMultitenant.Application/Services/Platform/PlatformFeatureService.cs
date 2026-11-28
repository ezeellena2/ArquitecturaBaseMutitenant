using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

internal sealed class PlatformFeatureService(PlatformFeatureListBuilder listing, PlatformFeatureWriter writer,
    ITenantReader tenants, PlatformActionGuard guard, IUnitOfWork unitOfWork, IRequestValidator validator,
    TimeProvider clock, ILogger<PlatformFeatureService> logger) : IPlatformFeatureService
{
    public Task<Result<IReadOnlyList<PlatformFeatureResponse>>> ListAsync(Guid tenantId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ListPlatformFeatures", () => listing.ListAsync(tenantId, cancellationToken));

    public Task<Result<VersionResponse>> UpdateAsync(Guid tenantId, string key, UpdatePlatformFeatureRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdatePlatformFeature", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var tenant = await tenants.FindByIdAsync(tenantId, cancellationToken);
            if (tenant is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
            var entered = await guard.EnterAsync(tenantId, request.Reason!, cancellationToken);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            try
            {
                var result = await unitOfWork.ExecuteInTransactionAsync(ct => writer.UpdateAsync(tenantId, key, request, ct),
                    CommitPolicy.OnSuccess, cancellationToken);
                return VersionResponse.Of(result);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == UniqueKeys.TenantFeature)
            {
                throw new ConcurrencyConflictException("The initial module configuration was changed concurrently.", exception);
            }
        });
}
