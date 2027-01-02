using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Serializa con el retiro del miembro y prepara una novedad por hecho en la transacción del productor.</summary>
internal sealed class NoticeHistoryRepository(ApplicationDbContext context, ITenantContext tenantContext,
    IMemberRepository members, IMemberReader reader, INoticeHistoryRetentionReader retention) : INoticeHistoryRepository
{
    public async Task<(MemberPeriodRow? Member, int RetentionDays)> LockAsync(
        Guid tenantId, Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        ct.ThrowIfCancellationRequested();
        if (!InScope(tenantId) || userId == Guid.Empty) return default;

        var member = await members.GetByUserIdAsync(userId, ct);
        if (member is not { Status: MemberStatus.Active, PeriodId: { } periodId } || member.Id == Guid.Empty
            || member.TenantId != tenantId || member.UserId != userId || !InScope(tenantId)) return default;

        await members.LockAsync(member.Id, ct);
        // La instancia seguida puede ser anterior al bloqueo. No adoptar un reingreso.
        if (!await StillCurrentAsync(tenantId, userId, periodId, ct)) return default;
        var days = await retention.FindRetentionDaysAsync(ct);
        return InScope(tenantId) ? (new MemberPeriodRow(periodId, member.Id, userId, member.Status), days) : default;
    }

    public async Task<bool> TryAddAsync(Guid tenantId, Guid userId, NoticeEntry entry, CancellationToken ct)
    {
        context.RequireTransaction();
        ArgumentNullException.ThrowIfNull(entry);
        ct.ThrowIfCancellationRequested();
        if (entry.TenantId != Guid.Empty || userId == Guid.Empty || !InScope(tenantId)) return false;

        var entries = context.Set<NoticeEntry>();
        if (IsPending(entries.Local, tenantId, entry)) return false;
        if (await entries.AnyAsync(row => row.TenantId == tenantId && row.MembershipPeriodId == entry.MembershipPeriodId
            && row.Kind == entry.Kind && row.OccurrenceId == entry.OccurrenceId, ct)) return false;
        if (!await StillCurrentAsync(tenantId, userId, entry.MembershipPeriodId, ct)) return false;

        ct.ThrowIfCancellationRequested();
        entries.Add(entry);
        return true;
    }

    public Task<NoticeEntry?> GetForUpdateAsync(Guid periodId, Guid entryId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<NoticeEntry>().FromSqlInterpolated($"""
            SELECT * FROM tenant."NoticeEntries"
            WHERE "TenantId" = {tenantId} AND "MembershipPeriodId" = {periodId} AND "Id" = {entryId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    // El núcleo sella la organización al guardar. Dos avisos preparados antes de ese paso aún no aparecen en SQL.
    internal static bool IsPending(IEnumerable<NoticeEntry> pending, Guid tenantId, NoticeEntry entry) =>
        pending.Any(row => (row.TenantId == Guid.Empty || row.TenantId == tenantId)
            && row.MembershipPeriodId == entry.MembershipPeriodId && row.Kind == entry.Kind
            && row.OccurrenceId == entry.OccurrenceId);

    private bool InScope(Guid tenantId) => tenantId != Guid.Empty
        && tenantContext.TenantKind != TenantKind.Personal && tenantContext.TenantId == tenantId;

    private async Task<bool> StillCurrentAsync(Guid tenantId, Guid userId, Guid periodId, CancellationToken ct) =>
        InScope(tenantId) && IsCurrent(await reader.FindByUserIdAsync(userId, ct), tenantId, userId, periodId)
        && InScope(tenantId);

    internal static bool IsCurrent(MemberRow? row, Guid tenantId, Guid userId, Guid periodId) =>
        periodId != Guid.Empty && row is { Status: MemberStatus.Active, UserStatus: UserStatus.Active }
        && row.TenantId == tenantId && row.UserId == userId && row.PeriodId == periodId;
}
