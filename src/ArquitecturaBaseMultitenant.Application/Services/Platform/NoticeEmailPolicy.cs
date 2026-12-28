using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Authentication;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Una organización solo puede enviar a un contacto verificado propio o administrado por ella.</summary>
internal static class NoticeEmailPolicy
{
    internal static bool Available(Guid tenantId, Guid? managedByTenantId, DateTime? verifiedAtUtc) =>
        verifiedAtUtc.HasValue && (managedByTenantId is null || managedByTenantId == tenantId);

    internal static MemberNoticeContactRow? Choose(Guid tenantId, IEnumerable<MemberNoticeContactRow> candidates) =>
        candidates.Where(contact => Available(tenantId, contact.ManagedByTenantId, contact.VerifiedAtUtc)
                && contact.Type is LoginMethodType.Email or LoginMethodType.Google && !string.IsNullOrWhiteSpace(contact.Address))
            .OrderByDescending(contact => contact.IsPrimary).ThenByDescending(contact => contact.VerifiedAtUtc)
            .ThenBy(contact => contact.Address, StringComparer.Ordinal).FirstOrDefault();
}
