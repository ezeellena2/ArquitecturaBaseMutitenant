using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Consulta la cuenta y el índice global de accesos sin leer Members fuera de su RLS.</summary>
internal sealed class UserTenantAccessReader(ApplicationDbContext context, IUserStatusReader users)
    : IUserTenantAccessReader, ITenantAdminReader, IActiveSessionReader
{
    public async Task<bool> IsActiveAsync(Guid userId, Access access, Guid? tenantId, TenantKind? kind, CancellationToken ct)
    {
        var valid = access switch
        {
            Access.Platform => tenantId is null && kind is null,
            Access.Consumer => tenantId is not null && kind == TenantKind.Personal,
            Access.Business => tenantId is not null && kind == TenantKind.Business,
            _ => false,
        };
        if (!valid || userId == Guid.Empty || tenantId == Guid.Empty) return false;
        var platform = access == Access.Platform;
        // La cuenta local sólo puede denegar. Una entidad rastreada nunca sustituye la lectura actual de la base.
        if (context.Users.Local.SingleOrDefault(row => row.Id == userId) is { } local
            && (local.Status != UserStatus.Active || local.IsPlatformOperator != platform
                || local.OperatorInvitationExpiresAtUtc is not null)) return false;

        var account = context.Users.AsNoTracking().Where(user => user.Id == userId
            && user.Status == UserStatus.Active && user.IsPlatformOperator == platform
            && user.OperatorInvitationExpiresAtUtc == null);
        if (platform) return await account.AnyAsync(ct);
        return await (from user in account
                      join member in context.UserTenantAccesses.AsNoTracking() on user.Id equals member.UserId
                      join tenant in context.Tenants.AsNoTracking() on member.TenantId equals tenant.Id
                      where member.TenantId == tenantId && member.Status == MemberStatus.Active
                          && tenant.Kind == kind && tenant.Status == TenantStatus.Active
                      select user.Id).AnyAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListActiveBusinessIdsAsync(Guid userId, Guid? after, int limit, CancellationToken ct) =>
        await (from access in context.UserTenantAccesses.AsNoTracking()
               join tenant in context.Tenants.AsNoTracking() on access.TenantId equals tenant.Id
               where access.UserId == userId && access.Status == MemberStatus.Active
                   && tenant.Kind == TenantKind.Business && tenant.Status == TenantStatus.Active
                   && (!after.HasValue || tenant.Id.CompareTo(after.Value) > 0)
               orderby tenant.Id
               select tenant.Id).Take(limit).ToArrayAsync(ct);

    public async Task<IReadOnlyList<UserTenantAccessRow>> ListForUserAsync(Guid userId,
        CancellationToken cancellationToken) =>
        await (from access in context.UserTenantAccesses.AsNoTracking()
               join tenant in context.Tenants.AsNoTracking() on access.TenantId equals tenant.Id
               where access.UserId == userId
               orderby access.JoinedAtUtc, tenant.Name, tenant.Id
               select new UserTenantAccessRow(tenant.Id, tenant.Kind, tenant.Name, tenant.Slug,
                   tenant.Status, access.Status, access.JoinedAtUtc, access.RoleName))
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListOwnedBusinessTenantIdsAsync(Guid userId, CancellationToken ct)
    {
        if (userId == Guid.Empty) throw new ArgumentException("The user id cannot be empty.", nameof(userId));
        var tenantIds = await (from access in context.UserTenantAccesses.AsNoTracking()
                               join tenant in context.Tenants.AsNoTracking() on access.TenantId equals tenant.Id
                               where access.UserId == userId && access.RoleName == SystemRoles.TenantAdmin
                                   && access.Status == MemberStatus.Active && tenant.Kind == TenantKind.Business
                                   && tenant.Status != TenantStatus.Closed
                               select tenant.Id)
            .Distinct().Order().ToArrayAsync(ct);
        return tenantIds.Length > 0 && await users.ListActiveAsync([userId], ct) is { Count: > 0 }
            ? tenantIds : [];
    }

    public async Task<IReadOnlyList<Guid>> ListOwnedOpenTenantIdsAsync(Guid userId, CancellationToken ct)
    {
        if (userId == Guid.Empty) throw new ArgumentException("The user id cannot be empty.", nameof(userId));
        return await (from access in context.UserTenantAccesses.AsNoTracking()
                      join tenant in context.Tenants.AsNoTracking() on access.TenantId equals tenant.Id
                      where access.UserId == userId && access.RoleName == SystemRoles.TenantAdmin
                          && access.Status == MemberStatus.Active && tenant.Kind == TenantKind.Business
                          && tenant.Status != TenantStatus.Closed
                      select tenant.Id)
            .Distinct().Order().ToArrayAsync(ct);
    }

    // Desde los miembros de quien gestiona, que tienen índice: de cada uno, su correo y las organizaciones de las que es Dueño.
    public async Task<IReadOnlyList<Guid>> ListOwnedWithEmailManagedByAsync(Guid managerTenantId, CancellationToken ct)
    {
        if (managerTenantId == Guid.Empty) throw new ArgumentException("A tenant id is required.", nameof(managerTenantId));
        return await (from managed in context.UserTenantAccesses.AsNoTracking()
                      join method in context.LoginMethods.AsNoTracking() on managed.UserId equals method.UserId
                      join owned in context.UserTenantAccesses.AsNoTracking() on managed.UserId equals owned.UserId
                      join tenant in context.Tenants.AsNoTracking() on owned.TenantId equals tenant.Id
                      where managed.TenantId == managerTenantId && managed.Status == MemberStatus.Active
                          && method.ManagedByTenantId == managerTenantId && method.Type == LoginMethodType.Email && method.VerifiedAtUtc != null
                          && owned.TenantId != managerTenantId && owned.RoleName == SystemRoles.TenantAdmin && owned.Status == MemberStatus.Active
                          && tenant.Kind == TenantKind.Business && tenant.Status != TenantStatus.Closed
                      select tenant.Id)
            .Distinct().Order().ToArrayAsync(ct);
    }

    public async Task<int> CountOtherActiveOwnersAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("A tenant id is required.", nameof(tenantId));
        var userIds = await context.UserTenantAccesses.AsNoTracking()
            .Where(access => access.TenantId == tenantId && access.UserId != userId
                && access.RoleName == SystemRoles.TenantAdmin && access.Status == MemberStatus.Active)
            .Select(access => access.UserId).Distinct().ToArrayAsync(ct);
        return (await users.ListActiveAsync(userIds, ct)).Count;
    }

    public async Task<IReadOnlyList<ActiveTenantAdminEmail>> ListActiveVerifiedEmailRecipientsAsync(Guid tenantId, CancellationToken ct)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("A tenant id is required.", nameof(tenantId));
        var candidates = await (from access in context.UserTenantAccesses.AsNoTracking()
                                join tenant in context.Tenants.AsNoTracking() on access.TenantId equals tenant.Id
                                join method in context.LoginMethods.AsNoTracking() on access.UserId equals method.UserId
                                where access.TenantId == tenantId && access.RoleName == SystemRoles.TenantAdmin
                                    && access.Status == MemberStatus.Active && tenant.Kind == TenantKind.Business
                                    && tenant.Status == TenantStatus.Active && method.Type == LoginMethodType.Email
                                    && method.VerifiedAtUtc != null && (method.ManagedByTenantId == null ||
                                        (from managedAccess in context.UserTenantAccesses.AsNoTracking()
                                         join manager in context.Tenants.AsNoTracking() on managedAccess.TenantId equals manager.Id
                                         where managedAccess.UserId == access.UserId && managedAccess.TenantId == method.ManagedByTenantId
                                             && managedAccess.Status == MemberStatus.Active && manager.Status == TenantStatus.Active
                                         select managedAccess.UserId).Any())
                                select new { access.UserId, method.Value }).Distinct().ToArrayAsync(ct);
        var active = await users.ListActiveAsync(candidates.Select(value => value.UserId).Distinct().ToArray(), ct);
        return candidates.Where(value => active.Contains(value.UserId))
            .Select(value => new ActiveTenantAdminEmail(value.UserId, Email.Create(value.Value).Value))
            .OrderBy(value => value.UserId).ThenBy(value => value.Email.Value, StringComparer.Ordinal).ToArray();
    }
}
