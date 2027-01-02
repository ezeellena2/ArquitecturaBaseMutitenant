using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Reenvía una invitación o cambia el estado de una persona con el servicio de la pantalla. No sale por MCP.</summary>
internal sealed class OrganizationUserAccessActionWriter(IOrganizationUserService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
        ["POST api/users/invitations/{invitationId}/resend", "PUT api/users/{memberId}/status"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        switch (request)
        {
            case ResendOrganizationInvitationRequest resend:
                var issued = await service.ResendInvitationAsync(resend.InvitationId, ct);
                return issued.IsFailure ? issued.Error
                    : AssistantActionWriteResult.FromReceipt(IntegrationWriteReceipts.InvitationIssued(issued.Value));
            case ChangeOrganizationUserStatusRequest status:
                var changed = await service.ChangeStatusAsync(status, ct);
                return changed.IsFailure ? changed.Error
                    : AssistantActionWriteResult.FromReceipt(ActionWriteReceipts.MemberStatusChanged(status.MemberId));
            default:
                throw new InvalidOperationException("Unknown organization user access request.");
        }
    }
}
