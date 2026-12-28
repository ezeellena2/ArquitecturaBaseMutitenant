using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>La consulta parte siempre de Members y une la identidad solo para ese miembro.</summary>
internal sealed class MemberReader(ApplicationDbContext context, ITenantContext tenantContext) : IMemberReader
{
    public async Task<IReadOnlyList<MemberPeriodRow>> ListByPeriodIdsAsync(IReadOnlyCollection<Guid> periodIds,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(periodIds.Count, IMemberReader.MaxPeriodsPerQuery);
        if (periodIds.Count == 0) return [];
        // La versión anterior pudo quitar a alguien sin vaciar la columna.
        return await CurrentMembers()
            .Where(member => member.PeriodId != null && periodIds.Contains(member.PeriodId.Value)
                && member.UserId != null && (member.Status == MemberStatus.Active || member.Status == MemberStatus.Inactive))
            .Select(member => new MemberPeriodRow(member.PeriodId!.Value, member.Id, member.UserId!.Value, member.Status))
            .ToArrayAsync(cancellationToken);
    }

    public Task<Guid?> FindUserIdAsync(Guid memberId, CancellationToken cancellationToken) =>
        CurrentMembers().Where(member => member.Id == memberId)
            .Select(member => member.UserId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Guid>> ListUserIdsByMemberIdAsync(IReadOnlyCollection<Guid> memberIds,
        CancellationToken cancellationToken)
    {
        return await CurrentMembers().Where(member => memberIds.Contains(member.Id) && member.UserId != null)
            .Select(member => new { member.Id, UserId = member.UserId!.Value })
            .ToDictionaryAsync(member => member.Id, member => member.UserId, cancellationToken);
    }

    public async Task<IReadOnlyList<MemberSubjectStateRow>> ListSubjectStatesAsync(IReadOnlyCollection<Guid> memberIds,
        CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0) return [];
        return await CurrentMembers().Where(member => memberIds.Contains(member.Id))
            .Select(member => new MemberSubjectStateRow(member.Id, member.Status, member.UserId, member.RemovalReason))
            .ToArrayAsync(cancellationToken);
    }

    public Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        return Members(userId).SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MemberRow>> ListCurrentTenantAsync(CancellationToken cancellationToken)
    {
        return await Members().ToArrayAsync(cancellationToken);
    }

    private IQueryable<Member> CurrentMembers()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Members.AsNoTracking().Where(member => member.TenantId == tenantId);
    }

    private IQueryable<MemberRow> Members(Guid? userId = null)
    {
        var members = CurrentMembers();
        if (userId is { } id)
        {
            members = members.Where(member => member.UserId == id);
        }

        return from member in members.OrderBy(member => member.UserId)
               join user in context.Users.AsNoTracking() on member.UserId equals user.Id
               select new MemberRow(member.TenantId, user.Id, member.Status,
                   user.Status, user.DisplayName,
                   member.Status == MemberStatus.Active || member.Status == MemberStatus.Inactive ? member.PeriodId : null);
    }
}
