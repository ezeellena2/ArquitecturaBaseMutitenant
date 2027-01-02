using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Entrega el comprobante solo si el dato o la persona siguen en la organización y quien guardó conserva el permiso.</summary>
internal sealed class FormPersonDataReplayContributor(string kind, IIdempotentRequestContext context, IFormPersonDataReader personData)
    : IDurableIdempotencyContributor
{
    public string Kind { get; } = kind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (context.ActionCaller is not { } caller) return CapabilityErrors.NotAvailable;
        var exists = Kind == FormPersonDataReceipts.Values ? await personData.IsMemberAsync(targetId, ct)
            : await personData.FindAsync(targetId, ct) is not null;
        var permission = Kind == FormPersonDataReceipts.Values ? Permissions.Users.Manage : Permissions.Forms.PersonDataManage;
        if (!exists || !await caller.CanInvokeAsync(Access.Business, [permission], "forms", null, ct)) return CapabilityErrors.NotAvailable;
        return FormPersonDataReceipts.Saved(Kind, targetId);
    }
}
