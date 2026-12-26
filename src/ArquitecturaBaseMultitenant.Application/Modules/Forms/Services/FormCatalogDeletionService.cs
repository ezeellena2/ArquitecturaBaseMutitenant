using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormCatalogDeletionService(IFormCatalogDeletionReader reader, IFormCatalogRepository repository,
    IFormFolderRepository folders, FormCatalogDeletionAccessGuard access, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormCatalogDeletionService> logger) : IFormCatalogDeletionService
{
    public Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct) =>
        OperationLog.RunAsync<FormCatalogDeletionResponse>(logger, clock, "GetFormCatalogDeletion", async () =>
        {
            var allowed = await access.CheckAsync(refresh: false, ct);
            if (allowed.IsFailure) return allowed.Error;
            return await InspectAsync(catalogId, ct);
        });

    public Task<Result> DeleteAsync(Guid catalogId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeleteFormCatalog", async () =>
        {
            var allowed = await access.CheckAsync(refresh: true, ct);
            if (allowed.IsFailure) return allowed;
            if (version == 0) return RequestErrors.InvalidRequest;

            return await unitOfWork.ExecuteInTransactionAsync<Result>(async inner =>
            {
                await repository.LockForDeletionAsync(catalogId, inner);
                var catalog = await repository.GetByIdAsync(catalogId, version, inner);
                var current = await InspectAsync(catalogId, inner);
                if (current.IsFailure) return current.Error;
                if (catalog is null) return FormCatalogErrors.NotFound;
                if (current.Value.Version != version || catalog.Version != version) return RequestErrors.ConcurrencyConflict;
                if (!current.Value.CanDelete)
                    return FormCatalogErrors.DeletionBlocked((current.Value.Reason ?? FormCatalogDeletionReason.HistoryIncomplete).ToString());

                // Nivel 5 (tras nivel 1+3 de LockForDeletionAsync): desvincula carpetas sin tocar evidencia histórica 320. Antes de
                // bloquearlas se leen solo sus identificadores: un vínculo que se llevó el borrado de su carpeta daría un 409 falso.
                var folderIds = await folders.ListFolderIdsForCatalogAsync(catalogId, inner);
                if (folderIds.Count > 0)
                {
                    var affected = await folders.LockFoldersAsync(folderIds, inner);
                    folders.RemoveCatalogLinks(await folders.ListCatalogLinksForCatalogAsync(catalogId, inner));
                    foreach (var folder in affected.Values) folders.MarkUpdated(folder);
                }

                // FormCatalog es IAuditable. La baja y su auditoría se confirman con la misma unidad de trabajo.
                repository.Remove(catalog);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    private async Task<Result<FormCatalogDeletionResponse>> InspectAsync(Guid catalogId, CancellationToken ct)
    {
        var catalog = await reader.FindAsync(catalogId, ct);
        var allowed = await access.CheckAsync(refresh: true, ct);
        if (allowed.IsFailure) return allowed.Error;
        if (catalog is null) return FormCatalogErrors.NotFound;

        FormCatalogDeletionReason? reason = catalog switch
        {
            { ProposalState: FormCatalogProposalState.Pending } => FormCatalogDeletionReason.PendingProposal,
            { Source: not (FormCatalogSource.Manual or FormCatalogSource.Members or FormCatalogSource.Contacts) }
                => FormCatalogDeletionReason.ExternalSource,
            { HasKnownUse: true } => FormCatalogDeletionReason.Used,
            { HasEligibleHistory: true } => null,
            _ => FormCatalogDeletionReason.HistoryIncomplete,
        };
        return new FormCatalogDeletionResponse(reason is null, catalog.Version, catalog.OptionCount, reason);
    }
}
