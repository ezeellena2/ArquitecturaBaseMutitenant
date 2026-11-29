using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// Las empresas en que trabaja hoy una persona de la organización, las de «Tus empresas» del inicio: su miembro, su
/// membresía y la empresa, activos. Las leen el inicio, con los roles de cada una, y los roles de empresa de la persona.
/// </summary>
internal static class ActiveUserCompanies
{
    public static IQueryable<Row> Of(ApplicationDbContext context, Guid tenantId, Guid userId) =>
        from membership in context.CompanyMemberships.AsNoTracking()
        join member in context.Members.AsNoTracking()
            on new { membership.TenantId, membership.MemberId } equals new { member.TenantId, MemberId = member.Id }
        join company in context.Companies.AsNoTracking()
            on new { membership.TenantId, membership.CompanyId } equals new { company.TenantId, CompanyId = company.Id }
        where membership.TenantId == tenantId && member.UserId == userId
            && member.Status == MemberStatus.Active
            && membership.Status == CompanyMembershipStatus.Active
            && company.Status == CompanyStatus.Active
        select new Row { MemberId = membership.MemberId, CompanyId = company.Id, Name = company.Name };

    /// <summary>Una empresa activa de la persona, con el miembro que la tiene.</summary>
    internal sealed class Row
    {
        public Guid MemberId { get; init; }
        public Guid CompanyId { get; init; }
        public string Name { get; init; } = string.Empty;
    }
}
