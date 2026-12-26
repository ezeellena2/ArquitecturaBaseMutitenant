using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

/// <summary>Permite distinguir un período suspendido de uno terminado sin usarlo para conceder acceso.</summary>
public sealed record MemberPeriodRow(Guid PeriodId, Guid MemberId, Guid UserId, MemberStatus Status);
