using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

internal sealed class OrganizationUserMcpWriter(IOrganizationUserService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
        ["POST api/users/invitations", "PUT api/users/{memberId}", "DELETE api/users/{memberId}"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) => request switch
    {
        InviteOrganizationUserRequest invite => await InviteAsync(invite, ct),
        UpdateOrganizationUserRequest update => McpActionWriteResult.Of(await service.UpdateAsync(update, ct)),
        RemoveOrganizationUserRequest remove => await RemoveAsync(remove, ct),
        _ => throw new InvalidOperationException("Unknown organization user save request."),
    };

    private async Task<Result<McpActionWriteResult>> InviteAsync(InviteOrganizationUserRequest request, CancellationToken ct)
    {
        var result = await service.InviteAsync(request, ct);
        return result.IsFailure ? result.Error : McpActionWriteResult.FromReference(
            new(McpActionWriteResult.Invitation, result.Value.InvitationId, StatusCodes.Status201Created, null));
    }

    private async Task<Result<McpActionWriteResult>> RemoveAsync(RemoveOrganizationUserRequest request, CancellationToken ct)
    {
        var result = await service.RemoveAsync(request.MemberId, request.Version, ct);
        return result.IsFailure ? result.Error : McpActionWriteResult.FromReference(
            new(McpActionWriteResult.MemberRemoval, request.MemberId, StatusCodes.Status200OK, null));
    }
}
