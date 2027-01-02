using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Relee el destino en la organización y autoriza la confirmación según la operación original.</summary>
internal sealed class FormEditReplayContributor(string kind, IIdempotentRequestContext context,
    IFormFolderReader folders, IFormCatalogReader catalogs) : IDurableIdempotencyContributor
{
    public string Kind { get; } = kind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (context.ActionCaller is not { } caller) return CapabilityErrors.NotAvailable;
        var exists = Kind switch
        {
            FormEditReceipts.Options => await catalogs.FindAsync(targetId, ct) is not null,
            FormEditReceipts.CatalogFolders => await folders.ListFolderIdsForCatalogAsync(targetId, ct) is not null,
            FormEditReceipts.FormFolders => await folders.ListFolderIdsForFormAsync(targetId, ct) is not null,
            FormEditReceipts.Folder or FormEditReceipts.Move or FormEditReceipts.FolderForms =>
                (await folders.ListAllMetaAsync(ct)).Any(folder => folder.Id == targetId),
            _ => false,
        };
        var permission = Kind is FormEditReceipts.Options or FormEditReceipts.CatalogFolders
            ? Permissions.Forms.CatalogsManage : Permissions.Forms.Manage;
        if (!exists || !await caller.CanInvokeAsync(Access.Business, [permission], "forms", null, ct))
            return CapabilityErrors.NotAvailable;
        return FormEditReceipts.Saved(Kind, targetId);
    }
}
