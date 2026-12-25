using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentAccountDeletionParticipant(IFormDocumentRepository documents, StoredFileWriter files, ITenantContext tenant)
    : IAccountDeletionParticipant
{
    public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);

    public Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
    public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public async Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
    {
        if (context.TenantKind != TenantKind.Business || context.TenantId is not { } organization) return;
        if (tenant.RequiredTenantId != organization) throw new InvalidOperationException("Document cleanup requires the caller's organization.");
        foreach (var document in await documents.ListBySenderForUpdateAsync(context.UserId, ct))
        {
            if (document.RecordId is not null) document.ForgetSender();
            else
            {
                documents.Remove(document);
                await files.ReleaseRetainedAsync(document.FileId, FormDocument.FileUse, document.Id, ct);
            }
        }
    }

    // La cuenta que mandó un documento es la de un miembro; si escribió un cliente, queda como contacto.
    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);
}
