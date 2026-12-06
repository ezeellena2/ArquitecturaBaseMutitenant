using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Los datos de las personas de la organización (E16). Cada escritura valida afuera y usa una sola UoW, con los bloqueos y las
/// reglas de <see cref="FormPersonDataEditor"/>; los índices únicos del nombre y de la clave quedan de respaldo y se traducen a sus
/// errores. «Lo usan» nombra formularios solo a quien tiene <c>forms.read</c>: sin él, el listado trae la cantidad y
/// <c>InUse</c>, ninguna pregunta.
/// </summary>
internal sealed class FormPersonDataService(IFormPersonDataReader reader, FormPersonDataEditor editor, IPermissionService permissions,
    ICurrentUser user, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<FormPersonDataService> logger)
    : IFormPersonDataService
{
    public Task<Result<PagedResult<FormPersonDataRow>>> ListAsync(ListFormPersonDataRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormPersonDataRow>>(logger, clock, "ListFormPersonData", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await reader.ListAsync(request, cancellationToken);
            return await CanReadFormsAsync(cancellationToken) ? page : page.Map(row => row with { UsedBy = null });
        });
    }

    public Task<Result<FormPersonDataRow>> CreateAsync(CreateFormPersonDataRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormPersonDataRow>(logger, clock, "CreateFormPersonData", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await SaveAsync(ct => editor.CreateAsync(request, ct), cancellationToken);
            if (saved.IsFailure) return saved.Error;
            // La versión es la que trajo el INSERT, nunca la de una relectura (concurrencia.md).
            var row = await reader.FindAsync(saved.Value.Id, cancellationToken)
                ?? throw new InvalidOperationException("The data item that was just created can't be read.");
            return row with
            {
                Version = saved.Value.Version,
                UsedBy = await CanReadFormsAsync(cancellationToken) ? row.UsedBy : null,
            };
        });
    }

    public Task<Result<VersionResponse>> UpdateAsync(UpdateFormPersonDataRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdateFormPersonData", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var canReadForms = await CanReadFormsAsync(cancellationToken);
            var saved = await SaveAsync(ct => editor.UpdateAsync(request, canReadForms, ct), cancellationToken);
            if (saved.IsFailure) return saved.Error;
            return new VersionResponse(saved.Value.Version);
        });
    }

    public Task<Result<PagedResult<FormPersonDataCatalogRow>>> ListCatalogsAsync(ListFormPersonDataLookupsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormPersonDataCatalogRow>>(logger, clock, "ListFormPersonDataCatalogs", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await reader.ListCatalogsAsync(request, cancellationToken);
        });
    }

    private async Task<Result<FormPersonDataDefinition>> SaveAsync(
        Func<CancellationToken, Task<Result<FormPersonDataDefinition>>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(work, CommitPolicy.OnSuccess, cancellationToken);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPersonDataName)
        {
            return FormPersonDataErrors.NameDuplicate;
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPersonDataKey)
        {
            return FormPersonDataErrors.KeyDuplicate;
        }
    }

    private Task<bool> CanReadFormsAsync(CancellationToken ct) =>
        user.UserId is { } me ? permissions.HasPermissionAsync(me, Permissions.Forms.Read, ct) : Task.FromResult(false);
}
