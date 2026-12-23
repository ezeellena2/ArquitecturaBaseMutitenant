using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantBudgetAlertRepository(ApplicationDbContext db, OutboxOrderingKeyHasher keys) : IAssistantBudgetAlertRepository
{
    public async Task<AssistantBudgetAlert?> FindAsync(Guid monthId, AssistantKeyFunding funding, int threshold, CancellationToken ct)
    {
        db.RequireTransaction();
        await db.AcquireAdvisoryLocksAsync([AssistantLockKeys.BudgetAlert(monthId)], ct);
        var row = db.Set<AssistantBudgetAlert>().Local.SingleOrDefault(row => row.MonthId == monthId && row.Funding == funding && row.Threshold == threshold)
            ?? await db.Set<AssistantBudgetAlert>().SingleOrDefaultAsync(row => row.MonthId == monthId && row.Funding == funding && row.Threshold == threshold, ct);
        if (row is not null && db.Entry(row).State == EntityState.Unchanged) await db.Entry(row).ReloadAsync(ct);
        return row;
    }
    public async Task<IReadOnlyList<Guid>> ListPendingAsync(DateTime nowUtc, Guid? after, int limit, CancellationToken ct) =>
        await (from row in db.Set<AssistantBudgetAlert>().AsNoTracking()
               join month in db.Set<AssistantBudgetMonth>() on row.MonthId equals month.Id
               where row.EnqueuedAtUtc == null && row.ExpiredAtUtc == null && month.StartUtc <= nowUtc
                   && (after == null || row.Id.CompareTo(after.GetValueOrDefault()) > 0)
               orderby row.Id
               select row.Id).Take(limit).ToArrayAsync(ct);

    public void TrackDelivery(Guid alertId, Guid messageId, Guid? userId, string address)
    {
        db.RequireTransaction();
        db.Add(AssistantBudgetDelivery.Create(alertId, messageId, userId, keys.Hash(OutboxChannel.Email, address)));
    }

    public Task<AssistantBudgetDispatch?> DispatchAsync(Guid messageId, string destination, CancellationToken ct)
    {
        var key = keys.Hash(OutboxChannel.Email, destination);
        return (from delivery in db.Set<AssistantBudgetDelivery>().AsNoTracking()
                join alert in db.Set<AssistantBudgetAlert>().AsNoTracking() on delivery.AlertId equals alert.Id
                join month in db.Set<AssistantBudgetMonth>().AsNoTracking() on alert.MonthId equals month.Id
                where delivery.MessageId == messageId && delivery.DestinationKey == key
                    && delivery.FinalStatus == null && alert.EnqueuedAtUtc != null
                select new AssistantBudgetDispatch(alert, month, delivery.UserId)).SingleOrDefaultAsync(ct);
    }

    public async Task SettleAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await (from delivery in db.Set<AssistantBudgetDelivery>()
                          join message in db.OutboxMessages on delivery.MessageId equals message.Id
                          where messageIds.Contains(delivery.MessageId) && delivery.FinalStatus == null
                              && message.NextAttemptAtUtc == null && message.LeaseId == null
                          select new { Delivery = delivery, message.Status }).ToArrayAsync(ct);
        foreach (var row in rows) row.Delivery.Settle(row.Status);
    }

    public async Task<AssistantBudgetAlert?> ClaimAsync(Guid id, CancellationToken ct)
    {
        db.RequireTransaction();
        var monthId = await db.Set<AssistantBudgetAlert>().AsNoTracking().Where(row => row.Id == id).Select(row => (Guid?)row.MonthId).SingleOrDefaultAsync(ct);
        if (monthId is null) return null;
        await db.AcquireAdvisoryLocksAsync([AssistantLockKeys.BudgetAlert(monthId.Value)], ct);
        return await db.Set<AssistantBudgetAlert>().FromSqlInterpolated($"SELECT * FROM platform.\"AssistantBudgetAlerts\" WHERE \"Id\" = {id} FOR UPDATE").SingleOrDefaultAsync(ct);
    }
    public void Add(AssistantBudgetAlert alert) { db.RequireTransaction(); db.Add(alert); }
}
