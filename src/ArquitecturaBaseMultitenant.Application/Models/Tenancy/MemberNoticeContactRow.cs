using ArquitecturaBaseMultitenant.Domain.Authentication;

namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

/// <summary>Un correo posible de un miembro activo con permiso en la organización.</summary>
public sealed record MemberNoticeContactRow(Guid UserId, string Name, string Culture, LoginMethodType Type,
    string Address, bool IsPrimary, Guid? ManagedByTenantId, DateTime? VerifiedAtUtc);
