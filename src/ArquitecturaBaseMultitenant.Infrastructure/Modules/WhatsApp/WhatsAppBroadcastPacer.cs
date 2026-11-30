using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Limita las difusiones por segundo y por número de WhatsApp (80/s estándar, 20/s en coexistencia) sin bloquear hilos:
/// cuando se agota el segundo actual devuelve la espera hasta el segundo UTC siguiente para que la cola lo postergue.
/// </summary>
internal sealed class WhatsAppBroadcastPacer(TimeProvider clock, ApplicationDbContext? context = null, ISecondWindowCounter? counter = null)
{
    private static readonly TimeSpan CounterGrace = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MinDeferDelay = TimeSpan.FromMilliseconds(50);

    public async Task<TimeSpan?> TryAcquireAsync(WhatsAppOutboundMessage message, CancellationToken ct)
    {
        if (message.BroadcastOrganizationId is null || (context is null && counter is null)) return null;
        var coexistence = await IsCoexistenceAsync(message.ChannelId, message.PhoneNumberId, ct);
        var limit = WhatsAppFeature.MessagesPerSecond(coexistence);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var secondStartUtc = WhatsAppFeature.TruncateToSecond(nowUtc);
        var secondEndUtc = secondStartUtc.AddSeconds(1);
        var epochSecond = new DateTimeOffset(secondStartUtc).ToUnixTimeSeconds();
        var key = $"wa-bc-mps:{message.PhoneNumberId}:{epochSecond}";
        var expiresAtUtc = secondEndUtc + CounterGrace;

        var admitted = counter is not null ? await counter.TryAdmitAsync(key, limit, expiresAtUtc, ct) : null;
        admitted ??= context is not null ? await TryAdmitDurableAsync(context, key, limit, expiresAtUtc, ct) : true;
        if (admitted.Value) return null;

        var remaining = secondEndUtc - nowUtc;
        return remaining < MinDeferDelay ? MinDeferDelay : remaining;
    }

    private Task<bool> IsCoexistenceAsync(Guid? channelId, string phoneNumberId, CancellationToken ct)
    {
        if (context is null) return Task.FromResult(false);
        if (channelId is { } id)
            return context.Set<WhatsAppChannel>().AsNoTracking()
                .Where(channel => channel.Id == id)
                .Select(channel => channel.Coexistence)
                .FirstOrDefaultAsync(ct);

        return string.IsNullOrWhiteSpace(phoneNumberId)
            ? Task.FromResult(false)
            : context.Set<WhatsAppChannel>().AsNoTracking()
                .Where(channel => channel.PhoneNumberId == phoneNumberId && channel.Status != WhatsAppNumberStatus.Disconnected)
                .Select(channel => channel.Coexistence)
                .FirstOrDefaultAsync(ct);
    }

    private static async Task<bool> TryAdmitDurableAsync(ApplicationDbContext context, string key, int limit,
        DateTime expiresAtUtc, CancellationToken ct)
    {
        var returned = await context.Database.SqlQuery<int>($"""
            INSERT INTO platform."RateLimitCounters" ("Key", "Count", "ExpiresAtUtc")
            VALUES ({key}, 1, {expiresAtUtc})
            ON CONFLICT ("Key") DO UPDATE
                SET "Count" = platform."RateLimitCounters"."Count" + 1
                WHERE platform."RateLimitCounters"."Count" < {limit}
            RETURNING "Count" AS "Value"
            """).ToListAsync(ct);
        return returned.Count > 0;
    }
}
