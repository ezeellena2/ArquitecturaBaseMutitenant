using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Entrega a cada participante la membresía que terminó. UserId es la cuenta desvinculada, nula al revocar una invitación.</summary>
public sealed record MembershipEndContext(Guid TenantId, Guid MemberId, Guid? PeriodId, Guid? UserId,
    MemberRemovalReason? Reason);
