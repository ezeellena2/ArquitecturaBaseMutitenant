namespace ArquitecturaBaseMultitenant.Application.Models.Idempotency;

/// <summary>Identidades y recibos técnicos de los efectos idempotentes de una credencial.</summary>
public static class IntegrationWriteReceipts
{
    public const string Role = "mcp.role";
    public const string Invitation = "mcp.invitation";
    public const string MemberRemoval = "mcp.member-removal";

    public static IdempotentReplayResponse RoleCreated(Guid id) =>
        IdempotentReplayResponse.Json(Role, id, 201, new { id });

    public static IdempotentReplayResponse InvitationIssued(Guid invitationId) =>
        IdempotentReplayResponse.Json(Invitation, invitationId, 201, new { invitationId });

    public static IdempotentReplayResponse MemberRemoved(Guid memberId) =>
        IdempotentReplayResponse.Json(MemberRemoval, memberId, 200, new { removed = true });
}
