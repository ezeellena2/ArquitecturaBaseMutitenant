using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Consulta en lote miembros activos, sus permisos de organización y contactos aptos para avisos.</summary>
internal sealed partial class MemberDirectoryReader
{
    public Task<MemberDocumentPreferencesRow?> FindDocumentPreferencesAsync(Guid userId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return (from member in context.Members.AsNoTracking()
                join user in context.Users.AsNoTracking() on member.UserId equals user.Id
                where member.TenantId == tenantId && member.UserId == userId && user.DeletedAtUtc == null
                    && user.DeletionLeaseId == null && !user.IsPlatformOperator
                select new MemberDocumentPreferencesRow(user.DisplayName, user.TimeZoneId)).SingleOrDefaultAsync(ct);
    }

    public Task<IReadOnlyList<MemberNoticeRow>> ListNoticeRecipientsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        ListNoticeRecipientsAsync(userIds, organizationRoleId: null, ct);

    public async Task<IReadOnlyList<MemberNoticeRow>> ListNoticeRecipientsAsync(IReadOnlyCollection<Guid> userIds, Guid? organizationRoleId,
        CancellationToken ct)
    {
        if (userIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var wanted = userIds.ToArray();
        var members = ActiveNoticeMembers(tenantId).Where(member => wanted.Contains(member.UserId));
        if (organizationRoleId is { } roleId)
        {
            var holders = OrganizationRoleHolders(tenantId, roleId);
            members = members.Where(member => holders.Contains(member.MemberId));
        }
        return await NoticeRecipients(members.OrderBy(row => row.UserId)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<MemberNoticeContactRow>> ListNoticeContactsAsync(string permission, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var tenantId = tenantContext.RequiredTenantId;
        var grants = OrganizationHoldersWithPermission(tenantId, permission);
        var contacts = from member in ActiveNoticeMembers(tenantId)
                       join method in context.LoginMethods.AsNoTracking() on member.UserId equals method.UserId
                       where grants.Contains(member.MemberId) && method.VerifiedAtUtc != null
                           && (method.ManagedByTenantId == null || method.ManagedByTenantId == tenantId)
                           && (method.Type == LoginMethodType.Email || method.Type == LoginMethodType.Google && method.ContactEmail != null)
                       select new MemberNoticeContactRow(member.UserId, member.Name, member.Culture, method.Type,
                           method.Type == LoginMethodType.Google ? method.ContactEmail!.Value : method.Value,
                           method.IsPrimary, method.ManagedByTenantId, method.VerifiedAtUtc);
        return await contacts.ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListLiveNoticeRecipientsAsync(string permission, Guid? participantId, Guid? participantPeriodId,
        Guid? afterUserId, int limit, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, PagedRequest.MaxPageSize);
        var tenantId = tenantContext.RequiredTenantId;
        var grants = OrganizationHoldersWithPermission(tenantId, permission);
        var members = ActiveNoticeMembers(tenantId).Where(member => member.PeriodId != null
            && (grants.Contains(member.MemberId) || member.UserId == participantId && member.PeriodId == participantPeriodId));
        if (afterUserId is { } after)
            members = members.Where(member => member.UserId.CompareTo(after) > 0);
        return await members.OrderBy(member => member.UserId).Select(member => member.UserId).Take(limit).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<MemberNoticeRow>> ListRoleNoticeRecipientsAsync(Guid roleId, Guid? afterUserId, int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, PagedRequest.MaxPageSize);
        var tenantId = tenantContext.RequiredTenantId;
        var holders = OrganizationRoleHolders(tenantId, roleId);
        var members = ActiveNoticeMembers(tenantId).Where(member => holders.Contains(member.MemberId));
        if (afterUserId is { } after)
            members = members.Where(member => member.UserId.CompareTo(after) > 0);
        return await NoticeRecipients(members.OrderBy(row => row.UserId).Take(limit)).ToListAsync(ct);
    }

    public Task<bool> HasActiveRoleHolderWithPermissionAsync(Guid roleId, string permission, IReadOnlyCollection<Guid> excludedUsers,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var tenantId = tenantContext.RequiredTenantId;
        var excluded = excludedUsers.ToArray();
        var organizationsGrants = context.Roles.AsNoTracking().Where(role => role.TenantId == tenantId
            && role.Scope == RoleScope.Organization && role.Permissions.Contains(permission));
        var members = ActiveNoticeMembers(tenantId).Where(member => !excluded.Contains(member.UserId));
        var assignments = context.RoleAssignments.AsNoTracking().Where(assignment => assignment.TenantId == tenantId
            && assignment.CompanyId == null);
        return members.AnyAsync(member =>
            assignments.Any(assignment => assignment.MemberId == member.MemberId && assignment.RoleId == roleId)
            && assignments.Any(assignment => assignment.MemberId == member.MemberId
                && organizationsGrants.Any(grant => grant.Id == assignment.RoleId)), ct);
    }

    /// <summary>Identificadores para cruzar participantes con membresías activas sin exponer datos de contacto al módulo.</summary>
    internal static IQueryable<NoticePeriod> ActiveNoticePeriods(ApplicationDbContext db, Guid tenantId) =>
        ActiveNoticeMembers(db, tenantId).Where(row => row.PeriodId != null)
            .Select(row => new NoticePeriod { UserId = row.UserId, PeriodId = row.PeriodId!.Value });

    internal sealed class NoticePeriod
    {
        public required Guid UserId { get; init; }
        public required Guid PeriodId { get; init; }
    }

    private IQueryable<NoticeMemberRow> ActiveNoticeMembers(Guid tenantId) => ActiveNoticeMembers(context, tenantId);

    private static IQueryable<NoticeMemberRow> ActiveNoticeMembers(ApplicationDbContext context, Guid tenantId) =>
        from member in context.Members.AsNoTracking()
        join user in context.Users.AsNoTracking() on member.UserId equals user.Id
        where member.TenantId == tenantId && member.Status == MemberStatus.Active
            && user.Status == UserStatus.Active && !user.IsPlatformOperator && user.DeletionLeaseId == null && user.DeletedAtUtc == null
        select new NoticeMemberRow
        {
            MemberId = member.Id,
            PeriodId = member.PeriodId,
            UserId = user.Id,
            Name = user.DisplayName ?? string.Empty,
            Email = user.EmailConfirmed ? user.Email : null,
            Culture = user.Culture,
            TimeZoneId = user.TimeZoneId,
        };

    private IQueryable<Guid> OrganizationHoldersWithPermission(Guid tenantId, string permission) =>
        from assignment in context.RoleAssignments.AsNoTracking()
        join role in context.Roles.AsNoTracking()
            on new { assignment.TenantId, RoleId = assignment.RoleId } equals new { role.TenantId, RoleId = role.Id }
        where assignment.TenantId == tenantId && assignment.CompanyId == null
            && role.Scope == RoleScope.Organization && role.Permissions.Contains(permission)
        select assignment.MemberId;

    private IQueryable<Guid> OrganizationRoleHolders(Guid tenantId, Guid roleId) =>
        from assignment in context.RoleAssignments.AsNoTracking()
        join role in context.Roles.AsNoTracking()
            on new { assignment.TenantId, RoleId = assignment.RoleId } equals new { role.TenantId, RoleId = role.Id }
        where assignment.TenantId == tenantId && assignment.RoleId == roleId && assignment.CompanyId == null
            && role.Scope == RoleScope.Organization
        select assignment.MemberId;

    private static IQueryable<MemberNoticeRow> NoticeRecipients(IQueryable<NoticeMemberRow> members) =>
        members.Select(member => new MemberNoticeRow(member.UserId, member.Name,
            member.Email == null ? null : Email.Create(member.Email).Value, member.Culture, member.TimeZoneId));

    private sealed class NoticeMemberRow
    {
        public required Guid MemberId { get; init; }
        public required Guid? PeriodId { get; init; }
        public required Guid UserId { get; init; }
        public required string Name { get; init; }
        public string? Email { get; init; }
        public required string Culture { get; init; }
        public required string TimeZoneId { get; init; }
    }
}
