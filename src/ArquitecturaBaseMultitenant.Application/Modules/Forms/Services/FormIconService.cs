using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Cambia solo el emoji bajo el bloqueo habitual del recurso. Vuelve a autorizar después de la espera y antes de
/// entregar la versión de la fila confirmada. Si el valor ya coincide, EF no genera una segunda escritura.
/// </summary>
internal sealed class FormIconService(IFormDefinitionRepository forms, IFormCatalogRepository catalogs,
    ICurrentUser user, FormExportAccessGuard access, IRequestValidator validator, IUnitOfWork work,
    TimeProvider clock, ILogger<FormIconService> logger, FormIconAvailability icons) : IFormIconService
{
    public Task<Result<FormIconResponse>> ChangeFormAsync(ChangeFormIconRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormIconResponse>(logger, clock, "ChangeFormIcon",
            () => ChangeAsync(request, Permissions.Forms.Manage, UpdateFormAsync, ct));

    public Task<Result<FormIconResponse>> ChangeCatalogAsync(ChangeFormIconRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormIconResponse>(logger, clock, "ChangeCatalogIcon",
            () => ChangeAsync(request, Permissions.Forms.CatalogsManage, UpdateCatalogAsync, ct));

    private async Task<Result<FormIconResponse>> ChangeAsync(ChangeFormIconRequest request, string permission,
        Func<ChangeFormIconRequest, CancellationToken, Task<Result<IVersioned>>> update, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!icons.EditingEnabled || user.IntegrationCredentialId is not null) return AccessErrors.Wrong;
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        var authorized = await access.CheckAsync(permission, ct);
        if (authorized.IsFailure) return authorized.Error;
        var saved = await work.ExecuteInTransactionAsync(inner => update(request, inner), CommitPolicy.OnSuccess, ct);
        if (saved.IsFailure) return saved.Error;
        var delivery = await access.CheckAsync(permission, ct);
        if (delivery.IsFailure) return delivery.Error;
        ct.ThrowIfCancellationRequested();
        return new FormIconResponse(request.Id, request.Icon, saved.Value.Version);
    }

    private async Task<Result<IVersioned>> UpdateFormAsync(ChangeFormIconRequest request, CancellationToken ct)
    {
        var state = await forms.LockStateAsync(request.Id, ct);
        var form = await forms.GetByIdAsync(request.Id, request.Version, ct);
        var authorized = await access.CheckAsync(Permissions.Forms.Manage, ct);
        if (authorized.IsFailure) return authorized.Error;
        if (state is null || form is null) return FormDefinitionErrors.NotFound;
        EnsureCurrent(request, form.Version, form.Icon);
        var result = form.ChangeIcon(state, request.Icon);
        return result.IsFailure ? result.Error : Result.Success<IVersioned>(form);
    }

    private async Task<Result<IVersioned>> UpdateCatalogAsync(ChangeFormIconRequest request, CancellationToken ct)
    {
        await catalogs.LockAsync([request.Id], ct);
        var catalog = await catalogs.GetByIdAsync(request.Id, request.Version, ct);
        var authorized = await access.CheckAsync(Permissions.Forms.CatalogsManage, ct);
        if (authorized.IsFailure) return authorized.Error;
        if (catalog is null) return FormCatalogErrors.NotFound;
        EnsureCurrent(request, catalog.Version, catalog.Icon);
        var result = catalog.ChangeIcon(request.Icon);
        return result.IsFailure ? result.Error : Result.Success<IVersioned>(catalog);
    }

    private static void EnsureCurrent(ChangeFormIconRequest request, uint version, string? icon)
    {
        if (request.Version != version || !string.Equals(request.ExpectedIcon, icon, StringComparison.Ordinal))
            throw new ConcurrencyConflictException("The resource changed since its icon was read.");
    }
}
