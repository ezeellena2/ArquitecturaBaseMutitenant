using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Reconstruye el recibo del rol durante la vigencia del vínculo, con acceso vivo a su alcance actual.</summary>
internal sealed class IntegrationRoleReplayContributor(IRoleReader roles, IntegrationCapabilityCaller caller) : IDurableIdempotencyContributor
{
    public string Kind => IntegrationWriteReceipts.Role;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        if (await roles.FindByIdAsync(targetId, cancellationToken) is not { } role
            || !await caller.CanInvokeAsync(Access.Business, [Permissions.Roles.Manage], null, role.CompanyId, cancellationToken))
            return RoleErrors.NotFound;
        return IntegrationWriteReceipts.RoleCreated(targetId);
    }
}

internal sealed class IntegrationInvitationReplayContributor(IInvitationReader invitations, IntegrationCapabilityCaller caller)
    : IDurableIdempotencyContributor
{
    public string Kind => IntegrationWriteReceipts.Invitation;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        if (!await caller.CanInvokeAsync(Access.Business, [Permissions.Users.Invite], null, null, cancellationToken)
            || await invitations.FindByIdAsync(targetId, cancellationToken) is null)
            return InvitationErrors.NotFound;
        return IntegrationWriteReceipts.InvitationIssued(targetId);
    }
}

/// <summary>La referencia de una baja conserva solo el recibo de que se completó la operación.</summary>
internal sealed class IntegrationMemberRemovalReplayContributor(IntegrationCapabilityCaller caller) : IDurableIdempotencyContributor
{
    public string Kind => IntegrationWriteReceipts.MemberRemoval;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken) =>
        await caller.CanInvokeAsync(Access.Business, [Permissions.Users.Manage], null, null, cancellationToken)
            ? IntegrationWriteReceipts.MemberRemoved(targetId)
            : MemberErrors.NotFound;
}
