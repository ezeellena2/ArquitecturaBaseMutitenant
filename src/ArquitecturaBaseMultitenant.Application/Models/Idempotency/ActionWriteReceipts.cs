namespace ArquitecturaBaseMultitenant.Application.Models.Idempotency;

/// <summary>Comprobantes de las acciones del núcleo que no salen por una integración. Solo llevan identificadores.</summary>
public static class ActionWriteReceipts
{
    public const string ModuleRequest = "action.module.request";
    public const string MemberStatus = "action.member.status";

    public static IdempotentReplayResponse ModuleRequested(Guid id) =>
        IdempotentReplayResponse.Json(ModuleRequest, id, 201, new { id });

    public static IdempotentReplayResponse MemberStatusChanged(Guid memberId) =>
        IdempotentReplayResponse.Json(MemberStatus, memberId, 200, new { saved = true });
}
