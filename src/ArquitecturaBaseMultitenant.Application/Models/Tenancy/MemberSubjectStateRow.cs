using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

/// <summary>Estado de una membresía citada en un mensaje del Asistente (invitación sin cuenta o vínculo a cuenta).</summary>
public sealed record MemberSubjectStateRow(Guid MemberId, MemberStatus Status, Guid? UserId);
