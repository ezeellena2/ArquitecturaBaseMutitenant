using System.Data.Common;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>
/// SKIP LOCKED protege el claim; el lease protege el envío entre transacciones. Lo que contesta sale antes que los avisos,
/// dentro de cada prioridad se rota entre organizaciones para que una difusión grande no frene a las demás, y un destino
/// espera mientras tenga algo anterior pendiente o en curso (ADR 0066). Una reserva que venció queda «Sin confirmar» y lo que
/// venció su plazo se descarta; ninguno de los dos vuelve a salir.
/// </summary>
internal sealed class OutboxDispatchStore(ApplicationDbContext context, TimeProvider clock,
    IOptions<OutboxOptions> options, IAfterCommit afterCommit, OutboxMetrics metrics,
    OutboxFairnessCursor fairness, OutboxSettlementNotifier? settlements = null, OutboxDrain? drain = null) : IOutboxDispatchStore
{
    private static readonly OutboxPriority[] ClaimOrder = [OutboxPriority.Reply, OutboxPriority.Notice];

    /// <summary>Ninguna organización tiene este id (<see cref="OutboxMessage.Enqueue"/> lo rechaza): «después de él» son todas.</summary>
    private static readonly Guid FromTheFirst = Guid.Empty;

    /// <summary>
    /// Lo que puede salir de una prioridad, en el orden de <c>IX_OutboxMessages_Rotation</c> (<c>Priority, TenantId,
    /// NextAttemptAtUtc, Id</c>, solo lo que todavía puede salir: <c>NextAttemptAtUtc &lt;= @nowUtc</c> lo implica), para que la
    /// lectura pare en la primera fila que pasa: nunca lee ni ordena toda la cola (KAN-113, <c>OutboxClaimVolumeTests</c>). Salta
    /// un destino con algo anterior (por creación) que sigue pendiente o en curso: lo que ya terminó no lo frena, y lo que venció
    /// su plazo tampoco, salvo que ya esté saliendo (tiene reserva: un envío en curso no se descarta). La reserva vencida se toma,
    /// para dejarla «Sin confirmar».
    /// </summary>
    private const string Claimable = """
        SELECT m."Id" FROM platform."OutboxMessages" m
        WHERE m."Status" IN ('Pending', 'Failed') AND m."NextAttemptAtUtc" <= @nowUtc
          AND (m."LeaseExpiresAtUtc" IS NULL OR m."LeaseExpiresAtUtc" <= @nowUtc)
          AND (m."DiscardAfterUtc" IS NULL OR m."DiscardAfterUtc" > @nowUtc OR m."LeaseId" IS NOT NULL)
          AND m."Channel" = ANY(@channels)
          AND NOT (m."Id" = ANY(@skipped))
          AND (m."OrderingKey" IS NULL OR NOT EXISTS (
            SELECT 1 FROM platform."OutboxMessages" e
            WHERE e."OrderingKey" = m."OrderingKey" AND e."Status" IN ('Pending', 'Failed')
              AND e."NextAttemptAtUtc" IS NOT NULL
              AND (e."DiscardAfterUtc" IS NULL OR e."DiscardAfterUtc" > @nowUtc OR e."LeaseId" IS NOT NULL)
              AND (e."CreatedAtUtc", e."Id") < (m."CreatedAtUtc", m."Id")))
          AND m."Priority" = @priority
        """;

    private const string ExpireBatchSql = """
        WITH due AS (
            SELECT x."Id"
            FROM platform."OutboxMessages" x
            WHERE x."Status" IN ('Pending', 'Failed')
              AND x."NextAttemptAtUtc" IS NOT NULL
              AND x."LeaseId" IS NULL
              AND x."DiscardAfterUtc" IS NOT NULL
              AND x."DiscardAfterUtc" <= @nowUtc
              AND x."Channel" = ANY(@channels)
            ORDER BY x."DiscardAfterUtc", x."Id"
            LIMIT @batchSize
            FOR UPDATE OF x SKIP LOCKED
        )
        UPDATE platform."OutboxMessages" u
        SET "Status" = 'Failed',
            "LastErrorCode" = @expiredCode,
            "ClosedAtUtc" = @nowUtc,
            "NextAttemptAtUtc" = NULL,
            "EncryptedPayload" = ''
        FROM due
        WHERE u."Id" = due."Id"
        RETURNING u."Id", u."Channel", u."TenantId"
        """;

    private const string InIndexOrder = """

        ORDER BY m."Priority", m."TenantId", m."NextAttemptAtUtc", m."Id"
        LIMIT 1 FOR UPDATE OF m SKIP LOCKED
        """;

    /// <summary>El turno de las organizaciones que siguen a <c>@after</c>; con <see cref="Guid.Empty"/>, desde la primera.</summary>
    private const string OrganizationsAfterSql = Claimable + """
         AND m."TenantId" > @after
        """ + InIndexOrder;

    /// <summary>El turno compartido de lo que no tiene organización.</summary>
    private const string WithoutOrganizationSql = Claimable + """
         AND m."TenantId" IS NULL
        """ + InIndexOrder;

    public async Task<bool> HasExpiredAsync(IReadOnlyCollection<string> channels, CancellationToken ct)
    {
        if (channels.Count == 0) return false;
        var channelArray = channels as string[] ?? [.. channels];
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var rows = await context.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
              SELECT 1 FROM platform."OutboxMessages" x
              WHERE x."Status" IN ('Pending', 'Failed')
                AND x."NextAttemptAtUtc" IS NOT NULL
                AND x."LeaseId" IS NULL
                AND x."DiscardAfterUtc" IS NOT NULL
                AND x."DiscardAfterUtc" <= {nowUtc}
                AND x."Channel" = ANY({channelArray})
            ) AS "Value"
            """).ToListAsync(ct);
        return rows.Count > 0 && rows[0];
    }

    public async Task<IReadOnlyList<OutboxExpiredMessage>> ExpireNextBatchAsync(IReadOnlyCollection<string> channels, CancellationToken ct)
    {
        context.RequireTransaction();
        if (channels.Count == 0) return [];
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var channelArray = channels as string[] ?? [.. channels];
        var batchSize = Math.Max(1, options.Value.BatchSize);
        var expired = new List<OutboxExpiredMessage>();

        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = ExpireBatchSql;
        AddParameter(command, "nowUtc", nowUtc);
        AddParameter(command, "channels", channelArray);
        AddParameter(command, "batchSize", batchSize);
        AddParameter(command, "expiredCode", OutboxMessage.ExpiredCode);

        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetGuid(0);
            var channel = reader.GetString(1);
            Guid? tenantId = await reader.IsDBNullAsync(2, ct) ? null : reader.GetGuid(2);
            expired.Add(new OutboxExpiredMessage(id, channel, tenantId, nowUtc));
            afterCommit.Add(() => metrics.Discarded(channel));
        }

        return expired;
    }

    public async Task<OutboxDispatchClaim?> ClaimNextAsync(IReadOnlyCollection<string> channels, CancellationToken ct)
    {
        context.RequireTransaction();
        if (channels.Count == 0) return null;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var settings = options.Value;
        var skipped = new List<Guid>();
        var settled = false;
        for (var scan = 0; scan < settings.BatchSize; scan++)
        {
            if (await LockNextIdAsync(channels.ToArray(), skipped.ToArray(), nowUtc, ct) is not { } id) return null;
            var tracked = WasTracked(id);
            var message = await context.OutboxMessages.SingleAsync(value => value.Id == id, ct);
            if (tracked) await context.Entry(message).ReloadAsync(ct);
            var claimed = message.TryClaim(Guid.CreateVersion7(), nowUtc, TimeSpan.FromSeconds(settings.LeaseSeconds),
                settings.MaxAttemptsFor(message.Channel));
            if (claimed == OutboxClaimResult.Claimed)
            {
                fairness.Record(message.Priority, message.TenantId);
                return new OutboxDispatchClaim(message.Id, message.LeaseId!.Value, message.Channel, message.EncryptedPayload,
                    message.DiscardAfterUtc, message.TenantId);
            }
            if (claimed is OutboxClaimResult.Interrupted or OutboxClaimResult.Exhausted)
                settlements?.Schedule(message);
            settled |= claimed is OutboxClaimResult.Interrupted or OutboxClaimResult.Exhausted or OutboxClaimResult.Expired;
            skipped.Add(message.Id);
        }
        // Se agotó la página conciliando filas sin llegar a reservar otra. La misma señal debe poder
        // terminar las páginas siguientes, solo si hubo avance confirmado y respetando el corte del drenaje.
        if (settled && drain is not null) afterCommit.Add(drain.RequestAnotherPass);
        return null;
    }

    public async Task<string?> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt, CancellationToken ct)
    {
        var message = await LockAsync(messageId, ct);
        if (message is null || !message.TryComplete(leaseId, receipt.Outcome, receipt.ProviderMessageId, receipt.SafeCode,
                clock.GetUtcNow().UtcDateTime, TimeSpan.FromSeconds(options.Value.RetryBaseDelaySeconds),
                options.Value.MaxAttemptsFor(message.Channel), receipt.DeferDelay, receipt.PausedReplyExpiresAtUtc,
                receipt.ExpiredBeforeSend)) return null;
        var channel = message.Channel;
        if (receipt.IsAccepted) afterCommit.Add(() => metrics.Sent(channel));
        if (message.NextAttemptAtUtc is not { } nextUtc) settlements?.Schedule(message);
        else if (drain is not null) afterCommit.Add(() => drain.NoteScheduledRetry(nextUtc));
        return channel;
    }

    public async Task<bool> ReleaseAsync(Guid messageId, Guid leaseId, CancellationToken ct) =>
        await LockAsync(messageId, ct) is { } message && message.TryRelease(leaseId);

    private sealed record DrainSchedule(DateTime? NextUtc, bool ExpiredLease);

    public async Task<DateTime?> FindNextDueAtUtcAsync(IReadOnlyCollection<string> channels, DateTime afterUtc, CancellationToken ct)
    {
        if (channels.Count == 0) return null;
        var channelArray = channels as string[] ?? [.. channels];
        // Una sonda de IX_OutboxMessages_Status_NextAttemptAtUtc_Id por estado, sin ordenar ni recorrer la cola (guardado.md,
        // KAN-113). Lo vencido antes de la vuelta no cuenta (la vuelta lo intentó, y si quedó llena el despacho no espera).
        var rows = await context.Database.SqlQuery<DrainSchedule>($"""
            SELECT LEAST(
              (SELECT p."NextAttemptAtUtc" FROM platform."OutboxMessages" p
               WHERE p."Status" = 'Pending' AND p."NextAttemptAtUtc" > {afterUtc} AND p."Channel" = ANY({channelArray})
               ORDER BY p."NextAttemptAtUtc" LIMIT 1),
              (SELECT f."NextAttemptAtUtc" FROM platform."OutboxMessages" f
               WHERE f."Status" = 'Failed' AND f."NextAttemptAtUtc" > {afterUtc} AND f."Channel" = ANY({channelArray})
               ORDER BY f."NextAttemptAtUtc" LIMIT 1)) AS "NextUtc",
              EXISTS (SELECT FROM platform."OutboxMessages" l
                      WHERE l."LeaseId" IS NOT NULL AND l."LeaseExpiresAtUtc" <= {afterUtc}
                        AND l."Channel" = ANY({channelArray}) AND l."Status" IN ('Pending','Failed')
                        AND l."NextAttemptAtUtc" <= {afterUtc}) AS "ExpiredLease"
            """).ToListAsync(ct);
        var schedule = rows.Single();
        // SKIP LOCKED pudo omitir una reserva que ya venció al entrar. Una fecha pasada provocaría
        // esperas cortas sin límite. La señal conserva el presupuesto de reentrega del transporte.
        if (schedule.ExpiredLease) throw new TimeoutException("An expired outbox reservation still needs reconciliation.");
        return schedule.NextUtc is { } next ? DateTime.SpecifyKind(next, DateTimeKind.Utc) : null;
    }

    public async Task<bool> HasDueAsync(IReadOnlyCollection<string> channels, CancellationToken ct)
    {
        if (channels.Count == 0) return false;
        var channelArray = channels as string[] ?? [.. channels];
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var rows = await context.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
              SELECT 1 FROM platform."OutboxMessages" m
              WHERE m."Status" IN ('Pending', 'Failed') AND m."NextAttemptAtUtc" <= {nowUtc}
                AND (m."LeaseExpiresAtUtc" IS NULL OR m."LeaseExpiresAtUtc" <= {nowUtc})
                AND m."Channel" = ANY({channelArray})
            ) OR EXISTS (
              SELECT 1 FROM platform."OutboxMessages" x
              WHERE x."Status" IN ('Pending', 'Failed')
                AND x."NextAttemptAtUtc" IS NOT NULL
                AND x."LeaseId" IS NULL
                AND x."DiscardAfterUtc" IS NOT NULL
                AND x."DiscardAfterUtc" <= {nowUtc}
                AND x."Channel" = ANY({channelArray})
            ) AS "Value"
            """).ToListAsync(ct);
        return rows.Count > 0 && rows[0];
    }

    // Incluye las entidades marcadas para borrar. El lock no actualiza una copia ya seguida por EF.
    private bool WasTracked(Guid id) => context.ChangeTracker.Entries<OutboxMessage>().Any(entry => entry.Entity.Id == id);

    private async Task<OutboxMessage?> LockAsync(Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tracked = WasTracked(messageId);
        var rows = await context.OutboxMessages.FromSqlInterpolated($"""
            SELECT * FROM platform."OutboxMessages" WHERE "Id" = {messageId} FOR UPDATE
            """).ToArrayAsync(ct);
        var message = rows.SingleOrDefault();
        if (message is not null && tracked) await context.Entry(message).ReloadAsync(ct);
        return message;
    }

    /// <summary>
    /// El próximo que le toca: lo que contesta y después los avisos y, dentro de cada prioridad, el turno que sigue al último que
    /// salió de esta copia (<see cref="Turns"/>). Cada turno es una lectura que para en su primera fila: en el caso común sale
    /// en la primera, y con la cola vacía son a lo sumo seis lecturas que no encuentran nada.
    /// </summary>
    private async Task<Guid?> LockNextIdAsync(string[] channels, Guid[] skipped, DateTime nowUtc, CancellationToken ct)
    {
        foreach (var priority in ClaimOrder)
            foreach (var after in Turns(fairness.LastFor(priority)))
                if (await LockFirstAsync(priority, after, channels, skipped, nowUtc, ct) is { } id) return id;
        return null;
    }

    /// <summary>
    /// Los turnos de una prioridad, en orden, después de <paramref name="last"/>, lo último que salió de esta copia: una
    /// organización es «las que siguen a esa», <see cref="FromTheFirst"/> es «desde la primera» y <see langword="null"/> es el turno
    /// compartido de lo que no tiene organización. Después de la última organización viene el turno compartido y después se vuelve
    /// a empezar; sin nada anterior, o después del turno compartido, se empieza por la primera.
    /// </summary>
    private static Guid?[] Turns(Guid? last) => last is { } tenantId && tenantId != OutboxFairnessCursor.WithoutOrganization
        ? [tenantId, null, FromTheFirst]
        : [FromTheFirst, null];

    private async Task<Guid?> LockFirstAsync(OutboxPriority priority, Guid? after, string[] channels, Guid[] skipped,
        DateTime nowUtc, CancellationToken ct)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = after is null ? WithoutOrganizationSql : OrganizationsAfterSql;
        AddParameter(command, "nowUtc", nowUtc);
        AddParameter(command, "channels", channels);
        AddParameter(command, "skipped", skipped);
        AddParameter(command, "priority", (short)priority);
        if (after is { } organization) AddParameter(command, "after", organization);
        return await command.ExecuteScalarAsync(ct) is Guid id ? id : null;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
