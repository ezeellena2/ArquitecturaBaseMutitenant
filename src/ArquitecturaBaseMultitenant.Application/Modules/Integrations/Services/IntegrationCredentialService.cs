using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>
/// Las credenciales de una organización, desde su pantalla o desde Plataforma: verlas, crearlas, rotarlas, cambiarles el nombre o los roles y
/// revocarlas. El secreto se muestra una sola vez.
/// </summary>
internal sealed class IntegrationCredentialService(IIntegrationCredentialReader reader, IntegrationCredentialScopeGuard scope,
    IntegrationCredentialGuard roles, IntegrationCredentialWriter writer, IntegrationCredentialExpiryIssuer expiries, IUserDisplayNameReader people,
    ITenantContext tenantContext, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<IntegrationCredentialService> logger)
    : IIntegrationCredentialService
{
    public Task<Result<PagedResult<IntegrationCredentialRow>>> ListAsync(Guid? targetTenantId,
        ListIntegrationCredentialsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<IntegrationCredentialRow>>(logger, clock, "ListIntegrationCredentials", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var entered = await scope.EnterForReadAsync(targetTenantId, manages: false, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            return await reader.ListAsync(request, clock.GetUtcNow().UtcDateTime, ct);
        });

    public Task<Result<IntegrationCredentialResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<IntegrationCredentialResponse>(logger, clock, "GetIntegrationCredential", async () =>
        {
            var entered = await scope.EnterForReadAsync(null, manages: false, ct);
            if (entered.IsFailure) return entered.Error;
            var row = await reader.FindByIdAsync(id, clock.GetUtcNow().UtcDateTime, ct);
            if (row is null) return IntegrationCredentialErrors.NotFound;
            return await WithCreatorAsync(row, ct);
        });

    public Task<Result<IssuedIntegrationCredentialResponse>> CreateAsync(Guid? targetTenantId, string? reason,
        CreateIntegrationCredentialRequest request, CancellationToken ct) =>
        SaveSecretAsync("CreateIntegrationCredential", targetTenantId, reason, request,
            token => writer.CreateAsync(tenantContext.RequiredTenantId, reason, request, token), ct);

    public Task<Result<IssuedIntegrationCredentialResponse>> RotateAsync(Guid? targetTenantId, string? reason,
        RotateIntegrationCredentialRequest request, CancellationToken ct) =>
        SaveSecretAsync("RotateIntegrationCredential", targetTenantId, reason, request,
            token => writer.RotateAsync(tenantContext.RequiredTenantId, reason, request, token), ct);

    public Task<Result<IntegrationCredentialResponse>> UpdateAsync(UpdateIntegrationCredentialRequest request,
        CancellationToken ct) =>
        OperationLog.RunAsync<IntegrationCredentialResponse>(logger, clock, "UpdateIntegrationCredential", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var entered = await scope.EnterForWriteAsync(null, null, ct);
            if (entered.IsFailure) return entered.Error;
            var saved = await unitOfWork.ExecuteInTransactionAsync(token => writer.UpdateAsync(request, token),
                CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;
            return await WithCreatorAsync(saved.Value.ToRow(clock.GetUtcNow().UtcDateTime), ct);
        });

    public Task<Result> RevokeAsync(Guid? targetTenantId, string? reason, RevokeIntegrationCredentialRequest request,
        CancellationToken ct) => OperationLog.RunAsync(logger, clock, "RevokeIntegrationCredential", async () =>
    {
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        var entered = await scope.EnterForWriteAsync(targetTenantId, reason, ct);
        if (entered.IsFailure) return entered.Error;
        using var lease = entered.Value;
        return await unitOfWork.ExecuteInTransactionAsync(token => writer.RevokeAsync(reason, request, token),
            CommitPolicy.OnSuccess, ct);
    });

    public Task<Result<PagedResult<IntegrationCompanyOptionRow>>> ListCompaniesAsync(Guid? targetTenantId,
        ListIntegrationCompaniesRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<IntegrationCompanyOptionRow>>(logger, clock, "ListIntegrationCompanies", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var entered = await scope.EnterForReadAsync(targetTenantId, manages: true, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            return await reader.ListCompaniesAsync(request, ct);
        });

    public Task<Result<PagedResult<IntegrationRoleOptionRow>>> ListRolesAsync(Guid? targetTenantId,
        ListIntegrationRolesRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<IntegrationRoleOptionRow>>(logger, clock, "ListIntegrationRoles", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var entered = await scope.EnterForReadAsync(targetTenantId, manages: true, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            if (request.CompanyId is { } companyId &&
                (await reader.ListActiveCompaniesByIdsAsync([companyId], ct)).Count == 0)
                return CompanyErrors.NotFound;
            return await reader.ListRolesAsync(request, await roles.ReadGrantableAsync(request.CompanyId, ct), ct);
        });

    private Task<Result<IssuedIntegrationCredentialResponse>> SaveSecretAsync<T>(string operation, Guid? targetTenantId,
        string? reason, T request, Func<CancellationToken, Task<Result<SavedIntegrationCredential>>> write, CancellationToken ct) =>
        OperationLog.RunAsync<IssuedIntegrationCredentialResponse>(logger, clock, operation, async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var entered = await scope.EnterForWriteAsync(targetTenantId, reason, ct);
            if (entered.IsFailure) return entered.Error;
            using var lease = entered.Value;
            Result<SavedIntegrationCredential> saved;
            try
            {
                saved = await unitOfWork.ExecuteInTransactionAsync(async token =>
                {
                    var written = await write(token);
                    // Crearla o rotarla fija su vencimiento: el aviso para su última semana queda con el mismo guardado.
                    if (written.IsSuccess) await expiries.ScheduleAsync(written.Value.Credential.ExpiresAtUtc, token);
                    return written;
                }, CommitPolicy.OnSuccess, ct);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == UniqueKeys.IntegrationCredentialPrefix)
            {
                throw new ConcurrencyConflictException("The integration token was issued concurrently.", exception);
            }

            if (saved.IsFailure) return saved.Error;
            var response = await WithCreatorAsync(saved.Value.ToRow(clock.GetUtcNow().UtcDateTime), ct);
            return new IssuedIntegrationCredentialResponse(response, saved.Value.Secret!);
        });

    private async Task<IntegrationCredentialResponse> WithCreatorAsync(IntegrationCredentialRow row, CancellationToken ct)
    {
        var authors = await people.FindAsync([row.CreatorId], ct);
        return new IntegrationCredentialResponse(row, authors.GetValueOrDefault(row.CreatorId) ?? AuditTexts.UnknownAccount());
    }
}
