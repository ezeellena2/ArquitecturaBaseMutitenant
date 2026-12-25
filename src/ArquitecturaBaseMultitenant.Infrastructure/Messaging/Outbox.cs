using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>
/// Agrega el mensaje cifrado al ChangeTracker del mismo caso de uso; UnitOfWork lo guarda. Del destino que lo ordena guarda
/// solo su HMAC.
/// </summary>
internal sealed class Outbox(
    ApplicationDbContext context,
    IPayloadProtector protector,
    TimeProvider timeProvider,
    IEnumerable<IChannelSender> senders,
    OutboxOrderingKeyHasher orderingKeys,
    ITenantContext? tenantContext = null) : IOutbox
{
    private readonly HashSet<string> _channels = senders.Select(sender => sender.Key)
        .ToHashSet(StringComparer.Ordinal);

    public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        context.RequireTransaction();

        if (!_channels.Contains(channel))
        {
            throw new ArgumentException("The outbox channel is not registered.", nameof(channel));
        }

        if (options?.DiscardAfterUtc is not { } discardAfterUtc)
        {
            throw new ArgumentException("DiscardAfterUtc is required.", nameof(options));
        }

        var orderingKey = options.Destination is null ? null : orderingKeys.Hash(channel, options.Destination);
        var encryptedPayload = protector.Protect(payload);
        var tenantId = options.TenantId ?? (!options.SuppressAmbientTenant && tenantContext?.TenantId is { } active && active != Guid.Empty ? active : null);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var message = options.ContinuationOf is { } originalId
            ? Continue(originalId, channel, orderingKey, tenantId, encryptedPayload, nowUtc, discardAfterUtc)
            : OutboxMessage.Enqueue(channel, encryptedPayload, nowUtc, userId,
                orderingKey, options.Priority, discardAfterUtc, tenantId, options.NotBeforeUtc);
        context.OutboxMessages.Add(message);
        return message.Id;
    }

    private OutboxMessage Continue(Guid originalId, string channel, string? orderingKey, Guid? tenantId, string encryptedPayload,
        DateTime nowUtc, DateTime discardAfterUtc)
    {
        // CompleteAsync ya tiene la fila bloqueada y acaba de confirmar su lease en esta misma transacción.
        var original = context.OutboxMessages.Local.SingleOrDefault(message => message.Id == originalId);
        if (original is null || original.Channel != channel || original.OrderingKey != orderingKey || original.TenantId != tenantId)
            throw new InvalidOperationException("A continuation must use the confirmed outbox destination.");

        return original.ContinueWith(encryptedPayload, nowUtc, discardAfterUtc);
    }

    /// <summary>
    /// <c>SKIP LOCKED</c> no espera a la copia que lo está reservando: esa reserva sigue, y el canal decide si sale. Bajo el lock
    /// se lee la tanda sin reutilizar versiones anteriores del contexto. Si ya había una instancia,
    /// la actualizamos con la misma lectura para conservar su identidad sin consultar por cada fila.
    /// </summary>
    public async Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messageIds);
        context.RequireTransaction();
        var withdrawn = new HashSet<Guid>();
        if (messageIds.Count == 0) return withdrawn;
        var ids = messageIds.ToArray();
        var messages = await context.OutboxMessages.FromSqlInterpolated($"""
            SELECT * FROM platform."OutboxMessages"
            WHERE "Id" = ANY({ids}) AND "Status" IN ('Pending', 'Failed') AND "NextAttemptAtUtc" IS NOT NULL AND "LeaseId" IS NULL
            ORDER BY "Id" FOR UPDATE SKIP LOCKED
            """).AsNoTracking().ToArrayAsync(ct);
        var tracked = context.OutboxMessages.Local.ToDictionary(message => message.Id);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var row in messages)
        {
            if (tracked.TryGetValue(row.Id, out var message))
            {
                var entry = context.Entry(message);
                entry.CurrentValues.SetValues(row);
                entry.OriginalValues.SetValues(row);
                entry.State = EntityState.Unchanged;
            }
            else
            {
                message = row;
                context.OutboxMessages.Attach(message);
            }
            if (message.TryWithdraw(nowUtc)) withdrawn.Add(message.Id);
        }
        return withdrawn;
    }
}
