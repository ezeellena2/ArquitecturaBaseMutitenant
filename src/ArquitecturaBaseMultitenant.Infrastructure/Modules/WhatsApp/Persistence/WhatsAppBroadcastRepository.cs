using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// Las difusiones y sus destinatarios, siempre dentro de la transacción del caso de uso. Varias copias atienden avisos de la misma difusión: lo
/// que el contexto ya seguía se vuelve a leer, así ninguna decide con lo que vio antes del bloqueo.
/// </summary>
internal sealed class WhatsAppBroadcastRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppBroadcastRepository
{
    public async Task LockDailyLimitAsync(Guid channelId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        // Primero el de la organización y después el del número, siempre en ese orden: dos llamadas, porque
        // AcquireAdvisoryLocksAsync ordena las claves de una misma lista por texto.
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantId, "whatsapp-broadcast-limit", tenantId)], ct);
        // Dos versiones conviven (ADR 0060): la anterior cuenta el tope bajo este lock del número, así que mientras pueda correr
        // se toma también. Sale un despliegue después de KAN-675, cuando ya no quede ninguna copia de la versión anterior.
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantId, "whatsapp-broadcast", channelId)], ct);
    }

    public async Task<WhatsAppBroadcast?> GetForUpdateAsync(Guid id, uint? expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        // El SELECT con bloqueo ya trae la versión actual si EF no seguía la entidad.
        var tracked = context.ChangeTracker.Entries<WhatsAppBroadcast>().Any(entry => entry.Entity.Id == id);
        var rows = await context.Set<WhatsAppBroadcast>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."WhatsAppBroadcasts" WHERE "TenantId" = {tenantId} AND "Id" = {id} FOR UPDATE
            """).ToArrayAsync(ct);
        var broadcast = rows.SingleOrDefault();
        if (broadcast is null) return null;
        if (tracked) await context.Entry(broadcast).ReloadAsync(ct);
        if (expectedVersion is { } version)
        {
            if (broadcast.Version != version) throw new ConcurrencyConflictException();
            context.Entry(broadcast).Property(value => value.Version).OriginalValue = version;
        }
        return broadcast;
    }

    public async Task<IReadOnlyList<WhatsAppBroadcastRecipient>> ListPendingAsync(Guid broadcastId, int limit, CancellationToken ct)
    {
        context.RequireTransaction();
        ForgetRecipients();
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppBroadcastRecipient>()
            .Where(value => value.TenantId == tenantId && value.BroadcastId == broadcastId && value.Status == WhatsAppRecipientStatus.Pending)
            .OrderBy(value => value.Id).Take(limit).ToArrayAsync(ct);
    }

    // Un aviso manda varias tandas con el mismo contexto. A los que encoló una, otra copia los puede haber devuelto: sin soltarlos, EF entrega la
    // instancia de antes (guardado.md) y su mensaje quedaría en la cola sin dueño.
    private void ForgetRecipients()
    {
        foreach (var entry in context.ChangeTracker.Entries<WhatsAppBroadcastRecipient>().Where(entry => entry.State == EntityState.Unchanged).ToArray())
            entry.State = EntityState.Detached;
    }

    public Task<bool> HasQueuedAsync(Guid broadcastId, CancellationToken ct) =>
        context.Set<WhatsAppBroadcastRecipient>().AnyAsync(value => value.TenantId == tenant.RequiredTenantId
            && value.BroadcastId == broadcastId && value.Status == WhatsAppRecipientStatus.Queued, ct);

    public async Task<IReadOnlyList<WhatsAppBroadcastRecipient>> ListQueuedAsync(Guid broadcastId, Guid? afterRecipientId, int limit,
        CancellationToken ct, bool onlyHeldByNumber = false)
    {
        context.RequireTransaction();
        ForgetRecipients();
        var tenantId = tenant.RequiredTenantId;
        return await (from recipient in context.Set<WhatsAppBroadcastRecipient>()
                          .Where(value => value.TenantId == tenantId && value.BroadcastId == broadcastId
                              && (value.Status == WhatsAppRecipientStatus.Queued || value.Status == WhatsAppRecipientStatus.Sent
                                  || value.Status == WhatsAppRecipientStatus.Replied)
                              && (afterRecipientId == null || value.Id.CompareTo(afterRecipientId.Value) > 0))
                          // Sin AsNoTracking: en EF vale para toda la consulta, y los destinatarios tienen que quedar seguidos.
                      join outbox in context.OutboxMessages
                          .Where(outbox => (outbox.Status == OutboxStatus.Pending || outbox.Status == OutboxStatus.Failed)
                              && outbox.NextAttemptAtUtc != null && outbox.LeaseId == null
                              && (!onlyHeldByNumber || outbox.LastErrorCode == WhatsAppBroadcastPermit.ChannelBlocked))
                          on recipient.OutboxMessageId equals (Guid?)outbox.Id
                      orderby recipient.Id
                      select recipient).Take(limit).ToArrayAsync(ct);
    }

    public async Task<WhatsAppBroadcastRecipient?> FindLatestSentAsync(Guid customerId, DateTime sinceUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppBroadcastRecipient>()
            .Where(value => value.TenantId == tenantId && value.CustomerId == customerId
                && (value.Status == WhatsAppRecipientStatus.Sent || value.Status == WhatsAppRecipientStatus.Delivered
                    || value.Status == WhatsAppRecipientStatus.Read || value.Status == WhatsAppRecipientStatus.Replied)
                && value.SentAtUtc >= sinceUtc)
            .OrderByDescending(value => value.SentAtUtc).ThenByDescending(value => value.Id).FirstOrDefaultAsync(ct);
    }

    public async Task<WhatsAppBroadcastRecipient?> GetByOutboxMessageForUpdateAsync(Guid outboxMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        // Si EF ya lo seguía de antes del lock, repetir la consulta no refresca la instancia (guardado.md): se relee.
        var tracked = context.Set<WhatsAppBroadcastRecipient>().Local.Any(value => value.OutboxMessageId == outboxMessageId);
        var rows = await context.Set<WhatsAppBroadcastRecipient>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppBroadcastRecipients" WHERE "TenantId" = {tenantId} AND "OutboxMessageId" = {outboxMessageId} FOR UPDATE
            """).ToArrayAsync(ct);
        var recipient = rows.SingleOrDefault();
        if (recipient is not null && tracked) await context.Entry(recipient).ReloadAsync(ct);
        return recipient;
    }

    public async Task<IReadOnlyList<WhatsAppBroadcastRecipient>> ListByOutboxMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds,
        CancellationToken ct)
    {
        context.RequireTransaction();
        if (outboxMessageIds.Count == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        var ids = outboxMessageIds.ToArray();
        var tracked = context.Set<WhatsAppBroadcastRecipient>().Local.Select(value => value.Id).ToHashSet();
        var rows = await context.Set<WhatsAppBroadcastRecipient>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppBroadcastRecipients" WHERE "TenantId" = {tenantId} AND "OutboxMessageId" = ANY({ids}) ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var recipient in rows.Where(value => tracked.Contains(value.Id)))
            await context.Entry(recipient).ReloadAsync(ct);
        return rows;
    }

    public void Add(WhatsAppBroadcast broadcast) { context.RequireTransaction(); _ = tenant.RequiredTenantId; context.Set<WhatsAppBroadcast>().Add(broadcast); }

    public void AddRecipients(IEnumerable<WhatsAppBroadcastRecipient> recipients)
    {
        context.RequireTransaction();
        _ = tenant.RequiredTenantId;
        context.Set<WhatsAppBroadcastRecipient>().AddRange(recipients);
    }
}
