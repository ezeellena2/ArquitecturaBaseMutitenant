using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Reconstruye la confirmación solo en la organización original y con permiso vigente.</summary>
internal sealed class FormSettingsUpdateIdempotencyContributor(IIdempotentRequestContext context, ITenantContext tenant,
    IFormSettingsReader settings) : IDurableIdempotencyContributor
{
    public string Kind => FormSettingsWriteReceipts.ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (context.ActionCaller is not { } caller || tenant.TenantId != targetId
            || await settings.FindOrganizationAsync(ct) is null
            || !await caller.CanInvokeAsync(Access.Business, [Permissions.Forms.Manage], "forms", null, ct))
            return CapabilityErrors.NotAvailable;
        return FormSettingsWriteReceipts.Saved(targetId);
    }
}
