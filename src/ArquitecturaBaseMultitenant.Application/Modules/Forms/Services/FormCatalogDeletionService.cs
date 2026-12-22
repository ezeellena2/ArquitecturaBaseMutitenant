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
    FormCatalogDeletionAccessGuard access, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormCatalogDeletionService> logger) : IFormCatalogDeletionService
{
    public Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct) =>
        OperationLog.RunAsync<FormCatalogDeletionResponse>(logger, clock, "GetFormCatalogDeletion", async () =>
        {
            var allowed = await access.CheckAsync(refresh: false, ct);
            if (allowed.IsFailure) return allowed.Error;
            return await InspectAsync(catalogId, ct);
        });

    public Task<Result> CheckConfirmationAsync(Guid catalogId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CheckFormCatalogDeletion", async () =>
        {
            var allowed = await access.CheckAsync(refresh: true, ct);
            if (allowed.IsFailure) return allowed;
            if (version == 0) return RequestErrors.InvalidRequest;

            return await unitOfWork.ExecuteInTransactionAsync<Result>(async inner =>
            {
                await repository.LockForDeletionAsync(catalogId, inner);
                var current = await InspectAsync(catalogId, inner);
                if (current.IsFailure) return current.Error;
                if (current.Value.Version != version) return RequestErrors.ConcurrencyConflict;
                // La continuidad comprobable en una base aún no cubre el traslado operativo.
                var reason = current.Value.Reason ?? FormCatalogDeletionReason.HistoryIncomplete;
                return FormCatalogErrors.DeletionBlocked(reason.ToString());
            }, CommitPolicy.OnSuccess, ct);
        });

    private async Task<Result<FormCatalogDeletionResponse>> InspectAsync(Guid catalogId, CancellationToken ct)
    {
        var catalog = await reader.FindAsync(catalogId, ct);
        var allowed = await access.CheckAsync(refresh: true, ct);
        if (allowed.IsFailure) return allowed.Error;
        if (catalog is null) return FormCatalogErrors.NotFound;

        var reason = catalog switch
        {
            { ProposalState: FormCatalogProposalState.Pending } => FormCatalogDeletionReason.PendingProposal,
            { Source: not (FormCatalogSource.Manual or FormCatalogSource.Members or FormCatalogSource.Contacts) }
                => FormCatalogDeletionReason.ExternalSource,
            { HasKnownUse: true } => FormCatalogDeletionReason.Used,
            _ => FormCatalogDeletionReason.HistoryIncomplete,
        };
        return new FormCatalogDeletionResponse(false, catalog.Version, catalog.OptionCount, reason);
    }
}
