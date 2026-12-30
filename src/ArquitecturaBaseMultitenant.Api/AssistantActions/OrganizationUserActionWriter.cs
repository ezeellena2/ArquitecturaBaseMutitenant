using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Aplica las acciones de Usuarios con el mismo servicio y los comprobantes del área.</summary>
internal sealed class OrganizationUserActionWriter(IOrganizationUserService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
        ["POST api/users/invitations", "PUT api/users/{memberId}", "DELETE api/users/{memberId}"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct) => request switch
    {
        InviteOrganizationUserRequest invite => await InviteAsync(invite, ct),
        UpdateOrganizationUserRequest update => AssistantActionWriteResult.Of(await service.UpdateAsync(update, ct)),
        RemoveOrganizationUserRequest remove => await RemoveAsync(remove, ct),
        _ => throw new InvalidOperationException("Unknown organization user save request."),
    };

    private async Task<Result<AssistantActionWriteResult>> InviteAsync(InviteOrganizationUserRequest request, CancellationToken ct)
    {
        var result = await service.InviteAsync(request, ct);
        return result.IsFailure ? result.Error
            : AssistantActionWriteResult.FromReceipt(IntegrationWriteReceipts.InvitationIssued(result.Value.InvitationId));
    }

    private async Task<Result<AssistantActionWriteResult>> RemoveAsync(RemoveOrganizationUserRequest request, CancellationToken ct)
    {
        var result = await service.RemoveAsync(request.MemberId, request.Version, ct);
        return result.IsFailure ? result.Error
            : AssistantActionWriteResult.FromReceipt(IntegrationWriteReceipts.MemberRemoved(request.MemberId));
    }
}
