using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Idempotency;

/// <summary>Reconstruye el recibo del rol durante la vigencia del vínculo, con acceso vivo a su alcance actual.</summary>
internal sealed class ActionRoleReplayContributor(IRoleReader roles, IIdempotentRequestContext context) : IDurableIdempotencyContributor
{
    public string Kind => IntegrationWriteReceipts.Role;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        if (context.ActionCaller is not { } caller || await roles.FindByIdAsync(targetId, cancellationToken) is not { } role
            || !await caller.CanInvokeAsync(Access.Business, [Permissions.Roles.Manage], null, role.CompanyId, cancellationToken))
            return RoleErrors.NotFound;
        return IntegrationWriteReceipts.RoleCreated(targetId);
    }
}

/// <summary>Entrega el identificador de la invitación solo si el titular aún puede invitar.</summary>
internal sealed class ActionInvitationReplayContributor(IInvitationReader invitations, IIdempotentRequestContext context)
    : IDurableIdempotencyContributor
{
    public string Kind => IntegrationWriteReceipts.Invitation;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        if (context.ActionCaller is not { } caller || await invitations.FindByIdAsync(targetId, cancellationToken) is null
            || !await caller.CanInvokeAsync(Access.Business, [Permissions.Users.Invite], null, null, cancellationToken))
            return InvitationErrors.NotFound;
        return IntegrationWriteReceipts.InvitationIssued(targetId);
    }
}

/// <summary>La referencia de una baja conserva solo el recibo de que se completó la operación.</summary>
internal sealed class ActionMemberRemovalReplayContributor(IIdempotentRequestContext context) : IDurableIdempotencyContributor
{
    public string Kind => IntegrationWriteReceipts.MemberRemoval;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken) =>
        context.ActionCaller is { } caller
            && await caller.CanInvokeAsync(Access.Business, [Permissions.Users.Manage], null, null, cancellationToken)
            ? IntegrationWriteReceipts.MemberRemoved(targetId)
            : MemberErrors.NotFound;
}
